namespace Smart.IO.ByteMapper.Generator;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Smart.IO.ByteMapper.Generator.Helpers;
using Smart.IO.ByteMapper.Generator.Models;

using SourceGenerateHelper;

// Parse/transform stage: converts Roslyn symbols into the equatable MapperMethodModel.
// Pure of any source emission; all diagnostics are collected here so the source builder can
// assume a valid model.
internal static class ByteMapperModelBuilder
{
    internal const string ByteReaderAttributeName = "Smart.IO.ByteMapper.ByteReaderAttribute";
    internal const string ByteWriterAttributeName = "Smart.IO.ByteMapper.ByteWriterAttribute";
    private const string MapAttributeName = "Smart.IO.ByteMapper.MapAttribute";
    private const string MapProfileAttributeName = "Smart.IO.ByteMapper.MapProfileAttribute";
    private const string MapFillerAttributeName = "Smart.IO.ByteMapper.MapFillerAttribute";
    private const string MapConstantAttributeName = "Smart.IO.ByteMapper.MapConstantAttribute";
    private const string ByteMapperPropertyAttributeOpenName = "Smart.IO.ByteMapper.ByteMapperPropertyAttribute`1";
    private const string ConverterSupportedTypesAttributeName = "Smart.IO.ByteMapper.ConverterSupportedTypesAttribute";
    private const string FastUnicodeConverterFullyQualifiedName = "global::Smart.IO.ByteMapper.Converters.FastUnicodeConverter";
    private const string SetsRequiredMembersAttributeName = "System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute";
    private const string MethodImplAttributeName = "System.Runtime.CompilerServices.MethodImplAttribute";

    public static Result<MapperMethodModel> Parse(GeneratorAttributeSyntaxContext context, MapperKind kind)
    {
        var syntax = (MethodDeclarationSyntax)context.TargetNode;
        if (context.SemanticModel.GetDeclaredSymbol(syntax) is not IMethodSymbol symbol)
        {
            return Results.Errors<MapperMethodModel>();
        }

        if (!symbol.IsStatic || !symbol.IsPartialDefinition || (symbol.PartialImplementationPart is not null))
        {
            return Results.Error<MapperMethodModel>(new DiagnosticInfo(Diagnostics.InvalidMethodDefinition, syntax.Identifier.GetLocation(), symbol.Name));
        }

        var containingType = symbol.ContainingType;
        if (!context.CanAddPartialDeclaration())
        {
            return Results.Error<MapperMethodModel>(new DiagnosticInfo(Diagnostics.InvalidContainingType, syntax.Identifier.GetLocation(), containingType.ToDisplayString()));
        }

        var ns = String.IsNullOrEmpty(containingType.ContainingNamespace.Name)
            ? string.Empty
            : containingType.ContainingNamespace.ToDisplayString();
        var containingTypes = new EquatableArray<string>(containingType.GetContainingTypes()
            .Append(containingType)
            .Select(static x => x.GetPartialDeclaration())
            .ToArray());
        var hintName = HintNameBuilder.BuildFromType(containingType);
        var signature = symbol.GetImplementationSignature(syntax);
        var typeName = containingType.ToDisplayString();
        var hasMethodImpl = symbol.HasAttribute(MethodImplAttributeName);

        Result<MapperMethodModel> Fallback(params DiagnosticInfo[] reported) =>
            new(
                new MapperMethodModel(
                    ns,
                    containingTypes,
                    hintName,
                    signature,
                    MapperShape.InPlace,
                    string.Empty,
                    0,
                    string.Empty,
                    string.Empty,
                    EquatableArray<MemberMappingModel>.Empty,
                    EquatableArray<TypeMappingModel>.Empty,
                    IsFallback: true,
                    TypeName: typeName),
                new EquatableArray<DiagnosticInfo>(reported));

        // Determine shape and target type / メソッドシグネチャからマッパーの形状とターゲット型を決定する
        var (shape, targetType, bufferParamName, targetParamName, errors) = DetermineShape(symbol, kind, syntax.Identifier.GetLocation());
        if (errors.Count > 0)
        {
            return Fallback(errors[0]);
        }

        if (targetType is null)
        {
            return Fallback(new DiagnosticInfo(Diagnostics.InvalidMethodSignature, syntax.Identifier.GetLocation(), symbol.Name));
        }

        // Check for SBM0101: return-value reader requires parameterless constructor
        // SBM0101 チェック: 戻り値型リーダーはデフォルトコンストラクターが必要
        if (shape == MapperShape.NewInstance)
        {
            if (targetType is INamedTypeSymbol namedTarget)
            {
                var hasDefaultCtor = namedTarget.IsValueType
                    ? !namedTarget.HasRequiredMembers()
                    : !namedTarget.IsAbstract &&
                      namedTarget.InstanceConstructors.Any(c => (c.Parameters.Length == 0) &&
                        context.SemanticModel.IsAccessible(syntax.SpanStart, c) && !IsObsoleteError(c) &&
                        (!namedTarget.HasRequiredMembers() || c.HasAttribute(SetsRequiredMembersAttributeName)));
                if (!hasDefaultCtor)
                {
                    return Fallback(new DiagnosticInfo(Diagnostics.TargetNotInstantiatable, syntax.Identifier.GetLocation(), symbol.Name));
                }
            }
        }

        // Get ByteReader/Writer attribute / ByteReader/Writer 属性を取得する
        var methodAttr = context.Attributes.FirstOrDefault();

        ITypeSymbol? profileType = null;
        var validateLayout = true;
        if (methodAttr is not null)
        {
            foreach (var na in methodAttr.NamedArguments)
            {
                if ((na.Key == "Profile") && (na.Value.Value is ITypeSymbol pt))
                {
                    profileType = pt;
                }

                if ((na.Key == "ValidateLayout") && (na.Value.Value is bool vl))
                {
                    validateLayout = vl;
                }
            }
        }

        // Determine attribute source type (Profile or Target) / 属性ソース型を決定する（Profile 指定があれば Profile 型、なければターゲット型）
        var attrSourceType = profileType ?? targetType;

        // Get [Map] / [MapProfile] from attribute source / 属性ソース型から [Map] / [MapProfile] を取得する
        // [Map] = object self-layout described by property attributes.
        // [MapProfile] = profile layout described by class-level [Map...Member] attributes.
        // [Map] = プロパティ属性で記述するオブジェクト自身のレイアウト。
        // [MapProfile] = クラスレベルの [Map...Member] 属性で記述するプロファイルのレイアウト。
        var mapAttr = attrSourceType.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == MapAttributeName);
        var mapProfileAttr = attrSourceType.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == MapProfileAttributeName);

        // SBM0102: [Map] and [MapProfile] are mutually exclusive / [Map] と [MapProfile] は併用不可
        if ((mapAttr is not null) && (mapProfileAttr is not null))
        {
            return Fallback(new DiagnosticInfo(Diagnostics.ConflictingMapAttributes, syntax.Identifier.GetLocation(), attrSourceType.Name));
        }

        var effectiveMapAttr = mapProfileAttr ?? mapAttr;
        if (effectiveMapAttr is null)
        {
            var diagId = profileType is not null ? Diagnostics.ProfileMissingMapAttribute : Diagnostics.MissingMapAttribute;
            return Fallback(new DiagnosticInfo(diagId, syntax.Identifier.GetLocation(), symbol.Name));
        }

        // Profile mode collects member mappings from class-level [Map...Member] attributes;
        // object mode collects them from property attributes (the original behavior).
        // プロファイルモードはクラスレベルの [Map...Member] 属性から、オブジェクトモードはプロパティ属性から
        // メンバーマッピングを収集する（後者が従来の挙動）。
        var isProfileMode = mapProfileAttr is not null;

        if (!effectiveMapAttr.TryGetConstructorArgument<int>(0, out var mapSize))
        {
            return Fallback();
        }

        // Parse optional Map settings / Map 属性のオプション設定を解析する
        var autoFiller = true;
        byte? nullFiller = null;
        var useDelimiter = true;
        byte[]? delimiter = null;
        foreach (var na in effectiveMapAttr.NamedArguments)
        {
            switch (na.Key)
            {
                case "AutoFiller" when na.Value.Value is bool af:
                    autoFiller = af;
                    break;
                case "UseDelimiter" when na.Value.Value is bool ud:
                    useDelimiter = ud;
                    break;
                case "NullFiller" when na.Value.Value is byte nf:
                    nullFiller = nf;
                    break;
                case "Delimiter" when na.Value.Kind == TypedConstantKind.Array:
                    var delimBytes = na.Value.Values
                        .Select(static v => v.Value is byte b ? b : (byte)0)
                        .ToArray();
                    if (delimBytes.Length > 0)
                    {
                        delimiter = delimBytes;
                    }
                    break;
            }
        }

        // Collect fillers and constants from type attributes / 型属性からフィラーと定数マッピングを収集する
        var typeMappings = CollectTypeMappings(attrSourceType);

        // Delimiter: written as constant at end of record / 区切り文字をレコード末尾の定数マッピングとして追加する
        if (useDelimiter && (delimiter is { Length: > 0 }))
        {
            // SBM0301: a delimiter longer than the record yields a negative offset / 区切り文字がレコード長を超えると負のオフセットになる
            if (delimiter.Length > mapSize)
            {
                return Fallback(new DiagnosticInfo(Diagnostics.InvalidOffset, syntax.Identifier.GetLocation(), symbol.Name, "Delimiter"));
            }
            typeMappings.Add(new TypeMappingModel(mapSize - delimiter.Length, delimiter.Length, TypeMappingKind.Constant, new EquatableArray<byte>(delimiter), 0));
        }

        // Collect member mappings / メンバーマッピングを収集する
        var compilation = context.SemanticModel.Compilation;
        var propertyAttrBase = compilation.GetTypeByMetadataName(ByteMapperPropertyAttributeOpenName);

        if (propertyAttrBase is null)
        {
            return Fallback();
        }

        var diagnostics = new List<DiagnosticInfo>();
        var target = new MappingTarget(context.SemanticModel, syntax.SpanStart, kind, shape);
        List<MemberMappingModel> members;
        if (isProfileMode)
        {
            members = CollectMemberMappings(compilation, target, symbol, attrSourceType, targetType, propertyAttrBase, syntax, diagnostics);

            // SBM0205: property-level mapping attributes are ignored under [MapProfile] / [MapProfile] 下ではプロパティのマッピング属性は無視される
            if (HasPropertyMappingAttribute(attrSourceType, propertyAttrBase))
            {
                diagnostics.Add(new DiagnosticInfo(Diagnostics.PropertyMappingIgnoredUnderProfile, syntax.Identifier.GetLocation(), attrSourceType.Name));
            }
        }
        else
        {
            members = CollectMembers(compilation, target, symbol, attrSourceType, targetType, profileType, propertyAttrBase, syntax, diagnostics);

            // SBM0206: class-level [Map...Member] attributes are ignored under [Map] / [Map] 下ではクラスレベルの [Map...Member] 属性は無視される
            if (HasMemberMappingAttribute(attrSourceType, propertyAttrBase))
            {
                diagnostics.Add(new DiagnosticInfo(Diagnostics.MemberAttributeRequiresProfile, syntax.Identifier.GetLocation(), attrSourceType.Name));
            }
        }

        // Layout resolution / レイアウトの解決（オフセット順ソート＆重複チェック＆サイズ超過チェック）
        ResolveLayout(
            members,
            typeMappings,
            validateLayout,
            attrSourceType.Name,
            symbol.Name,
            mapSize,
            syntax,
            diagnostics);

        // Auto-fill uncovered gaps in the write path / NullFiller が設定されている場合のみギャップを自動フィルする
        if (autoFiller && nullFiller.HasValue)
        {
            ApplyAutoFill(members, typeMappings, mapSize, nullFiller.Value);
        }

        var model = new MapperMethodModel(
            ns,
            containingTypes,
            hintName,
            signature,
            shape,
            targetType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            mapSize,
            bufferParamName,
            targetParamName,
            new EquatableArray<MemberMappingModel>(members),
            new EquatableArray<TypeMappingModel>(typeMappings),
            TypeName: typeName,
            HasMethodImpl: hasMethodImpl);

        return diagnostics.Count == 0
            ? Results.Success(model)
            : new Result<MapperMethodModel>(model, new EquatableArray<DiagnosticInfo>(diagnostics));
    }

    private static bool IsObsoleteError(ISymbol symbol) =>
        symbol.IsObsolete(out var isError) && isError;

    private static bool IsNonNullTarget(ITypeSymbol type) =>
        type.NullableAnnotation != NullableAnnotation.Annotated;

    private static bool IsReadOnlySpanOfByte(ITypeSymbol type)
    {
        return (type is INamedTypeSymbol { Name: "ReadOnlySpan", IsGenericType: true } named)
            && (named.ContainingNamespace.ToDisplayString() == "System")
            && (named.TypeArguments.Length == 1)
            && (named.TypeArguments[0].SpecialType == SpecialType.System_Byte);
    }

    private static bool IsSpanOfByte(ITypeSymbol type)
    {
        return (type is INamedTypeSymbol { Name: "Span", IsGenericType: true } named)
            && (named.ContainingNamespace.ToDisplayString() == "System")
            && (named.TypeArguments.Length == 1)
            && (named.TypeArguments[0].SpecialType == SpecialType.System_Byte);
    }

    private static (MapperShape Shape, ITypeSymbol? TargetType, string BufferParamName, string TargetParamName, List<DiagnosticInfo> Errors) DetermineShape(
        IMethodSymbol symbol, MapperKind kind, Location location)
    {
        var errors = new List<DiagnosticInfo>();

        if (kind == MapperKind.Reader)
        {
            // void Read(ReadOnlySpan<byte> source, T target)
            if (symbol.ReturnsVoid
                && (symbol.Parameters.Length == 2)
                && IsReadOnlySpanOfByte(symbol.Parameters[0].Type)
                && IsNonNullTarget(symbol.Parameters[1].Type)
                && (!symbol.Parameters[1].Type.IsValueType || (symbol.Parameters[1].RefKind == RefKind.Ref)))
            {
                return (MapperShape.InPlace, symbol.Parameters[1].Type, CSharpIdentifier.Escape(symbol.Parameters[0].Name), CSharpIdentifier.Escape(symbol.Parameters[1].Name), errors);
            }

            // T Read(ReadOnlySpan<byte> source)
            if (!symbol.ReturnsVoid
                && (symbol.Parameters.Length == 1)
                && IsReadOnlySpanOfByte(symbol.Parameters[0].Type))
            {
                return (MapperShape.NewInstance, symbol.ReturnType, CSharpIdentifier.Escape(symbol.Parameters[0].Name), "__target", errors);
            }
        }
        else
        {
            // void Write(Span<byte> destination, T source)
            if (symbol.ReturnsVoid
                && (symbol.Parameters.Length == 2)
                && IsSpanOfByte(symbol.Parameters[0].Type)
                && IsNonNullTarget(symbol.Parameters[1].Type))
            {
                return (MapperShape.WriteSpan, symbol.Parameters[1].Type, CSharpIdentifier.Escape(symbol.Parameters[0].Name), CSharpIdentifier.Escape(symbol.Parameters[1].Name), errors);
            }

            // byte[] Write(T source)
            if (!symbol.ReturnsVoid
                && (symbol.Parameters.Length == 1)
                && (symbol.ReturnType is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte })
                && IsNonNullTarget(symbol.Parameters[0].Type))
            {
                return (MapperShape.WriteAlloc, symbol.Parameters[0].Type, "__buffer", CSharpIdentifier.Escape(symbol.Parameters[0].Name), errors);
            }
        }

        errors.Add(new DiagnosticInfo(Diagnostics.InvalidMethodSignature, location, symbol.Name));
        return (MapperShape.InPlace, null, "buffer", "target", errors);
    }

    private static List<TypeMappingModel> CollectTypeMappings(ITypeSymbol type)
    {
        var result = new List<TypeMappingModel>();
        foreach (var attr in type.GetAttributes())
        {
            var attrClass = attr.AttributeClass?.ToDisplayString();
            if (attrClass == MapFillerAttributeName)
            {
                if (!attr.TryGetConstructorArgument<int>(0, out var offset) || !attr.TryGetConstructorArgument<int>(1, out var length))
                {
                    continue;
                }
                var filler = (byte)0x20;
                foreach (var na in attr.NamedArguments)
                {
                    if ((na.Key == "Filler") && (na.Value.Value is byte f))
                    {
                        filler = f;
                    }
                }
                result.Add(new TypeMappingModel(offset, length, TypeMappingKind.Filler, new EquatableArray<byte>([]), filler));
            }
            else if (attrClass == MapConstantAttributeName)
            {
                if (!attr.TryGetConstructorArgument<int>(0, out var offset) ||
                    !attr.TryGetConstructorArgument(1, out var contentArgument) ||
                    !contentArgument.TryGetValues<byte>(out var content))
                {
                    continue;
                }
                result.Add(new TypeMappingModel(offset, content.Length, TypeMappingKind.Constant, new EquatableArray<byte>([.. content]), 0));
            }
        }
        return result;
    }

    // Object mode: walk the properties of the attribute source type and read the converter
    // attribute hung on each property (the original behavior).
    // オブジェクトモード: 属性ソース型のプロパティを走査し、各プロパティに付いたコンバーター属性を読む（従来の挙動）。
    private static List<MemberMappingModel> CollectMembers(
        Compilation compilation,
        MappingTarget target,
        IMethodSymbol methodSymbol,
        ITypeSymbol attrSourceType,
        ITypeSymbol targetType,
        ITypeSymbol? profileType,
        INamedTypeSymbol propertyAttrBase,
        MethodDeclarationSyntax syntax,
        List<DiagnosticInfo> errors)
    {
        var members = new List<MemberMappingModel>();
        var propertyIndex = 0;

        // Walk properties in attribute source type and its base classes / 属性ソース型と基底クラスのプロパティを順に走査する
        foreach (var member in attrSourceType.GetPropertiesWithBase())
        {
            foreach (var attr in member.GetAttributes(inherit: true))
            {
                // ReSharper disable UseNullPropagation
                if (attr.AttributeClass is null)
                {
                    continue;
                }

                // Try to get Converter type from ByteMapperPropertyAttribute<TConverter>
                // ByteMapperPropertyAttribute<TConverter> からコンバーター型を取得する
                var converterBase = attr.AttributeClass.FindConverterAttributeBase(propertyAttrBase);
                if (converterBase is null)
                {
                    continue; // unrecognized converter attribute - skip
                }

                // Property attribute layout: ctorArgs[0] is offset / プロパティ属性のレイアウト: ctorArgs[0] はオフセット
                if (!attr.TryGetConstructorArgument<int>(0, out var offset))
                {
                    break;
                }

                // Determine actual property symbol on target / ターゲット型上の実プロパティシンボルを特定する
                var targetProp = member;
                if (profileType is not null)
                {
                    var found = targetType.FindPropertyWithBase(member.Name);
                    if (found is null)
                    {
                        errors.Add(new DiagnosticInfo(Diagnostics.ProfilePropertyNotFound, syntax.Identifier.GetLocation(), methodSymbol.Name, member.Name));
                        break;
                    }
                    targetProp = found;
                }

                var mapping = BuildMemberMapping(compilation, target, methodSymbol, attr, attr.AttributeClass, converterBase, targetProp, offset, leadingCtorArgs: 1, propertyIndex, syntax, errors);
                if (mapping is not null)
                {
                    members.Add(mapping);
                    propertyIndex++;
                }

                break; // Only first attribute per property / プロパティごとに最初の属性のみ処理する
            }
        }

        return members;
    }

    // Profile mode: walk the class-level [Map...Member] attributes on the profile and resolve each
    // target property by the member name carried in the attribute (ctorArgs[0]).
    // プロファイルモード: プロファイルのクラスレベル [Map...Member] 属性を走査し、属性が持つメンバー名
    // (ctorArgs[0]) で対象プロパティを引き当てる。
    private static List<MemberMappingModel> CollectMemberMappings(
        Compilation compilation,
        MappingTarget target,
        IMethodSymbol methodSymbol,
        ITypeSymbol attrSourceType,
        ITypeSymbol targetType,
        INamedTypeSymbol propertyAttrBase,
        MethodDeclarationSyntax syntax,
        List<DiagnosticInfo> errors)
    {
        var members = new List<MemberMappingModel>();
        var propertyIndex = 0;

        foreach (var attr in attrSourceType.GetAttributes())
        {
            if (attr.AttributeClass is not { } attrClass)
            {
                continue;
            }

            // Only attributes deriving from ByteMapperPropertyAttribute<TConverter> are member mappings.
            // ByteMapperPropertyAttribute<TConverter> 派生の属性のみがメンバーマッピング。
            var converterBase = attrClass.FindConverterAttributeBase(propertyAttrBase);
            if (converterBase is null)
            {
                continue; // [MapProfile] / [MapFiller] / [MapConstant] etc. - skip
            }

            // Member attribute layout: ctorArgs[0] is member name, ctorArgs[1] is offset
            // メンバー属性のレイアウト: ctorArgs[0] はメンバー名、ctorArgs[1] はオフセット
            if (!attr.TryGetConstructorArgument<string>(0, out var memberName) || String.IsNullOrEmpty(memberName) ||
                !attr.TryGetConstructorArgument<int>(1, out var offset))
            {
                continue;
            }

            var targetProp = targetType.FindPropertyWithBase(memberName);
            if (targetProp is null)
            {
                errors.Add(new DiagnosticInfo(Diagnostics.ProfilePropertyNotFound, syntax.Identifier.GetLocation(), methodSymbol.Name, memberName));
                continue;
            }

            var mapping = BuildMemberMapping(compilation, target, methodSymbol, attr, attrClass, converterBase, targetProp, offset, leadingCtorArgs: 2, propertyIndex, syntax, errors);
            if (mapping is not null)
            {
                members.Add(mapping);
                propertyIndex++;
            }
        }

        return members;
    }

    // Builds a single member mapping shared by both modes. Returns null (after adding a diagnostic)
    // when the converter does not satisfy the type/contract checks.
    // 両モードで共有する単一メンバーマッピングの組み立て。型/契約チェックを満たさない場合は
    // 診断を追加して null を返す。
    private static MemberMappingModel? BuildMemberMapping(
        Compilation compilation,
        MappingTarget target,
        IMethodSymbol methodSymbol,
        AttributeData attr,
        INamedTypeSymbol attrClass,
        INamedTypeSymbol converterBase,
        IPropertySymbol targetProp,
        int offset,
        int leadingCtorArgs,
        int propertyIndex,
        MethodDeclarationSyntax syntax,
        List<DiagnosticInfo> errors)
    {
        var converterType = converterBase.TypeArguments[0];
        var converterFqn = converterType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

        if (!target.CanMap(targetProp))
        {
            errors.Add(new DiagnosticInfo(Diagnostics.UnmappableProperty, syntax.Identifier.GetLocation(), methodSymbol.Name, targetProp.Name));
            return null;
        }

        // SBM0204: converter Read/Write must be instance methods / コンバーターの Read/Write はインスタンスメソッドである必要がある
        // The source builder always emits instance calls (field.Read / field.Write), so a static
        // Read or Write would break with a plain compile error rather than a diagnostic.
        var namedConverterType = converterType as INamedTypeSymbol;
        var readMethod = namedConverterType?.GetMembers("Read").OfType<IMethodSymbol>().FirstOrDefault();
        var writeMethod = namedConverterType?.GetMembers("Write").OfType<IMethodSymbol>().FirstOrDefault();

        // SBM0203: check [ConverterSupportedTypes] on the attribute class
        // SBM0203 チェック: 属性クラスの [ConverterSupportedTypes] でプロパティ型が許可されているか検証する
        var valueType = readMethod?.ReturnType ?? ((writeMethod is { Parameters.Length: 2 }) ? writeMethod.Parameters[1].Type : null);
        if (!CheckSupportedTypes(attrClass, targetProp.Type, valueType, syntax, methodSymbol, targetProp, errors))
        {
            return null;
        }

        var readValueOrDefault =
            (readMethod?.ReturnType is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullableReturn)
            && SymbolEqualityComparer.Default.Equals(nullableReturn.TypeArguments[0], targetProp.Type);
        if ((readMethod?.IsStatic == true) || (writeMethod?.IsStatic == true) ||
            !target.FitsConverter(compilation, readMethod, writeMethod, targetProp.Type, readValueOrDefault))
        {
            errors.Add(new DiagnosticInfo(Diagnostics.ConverterContractMismatch, syntax.Identifier.GetLocation(), methodSymbol.Name, targetProp.Name));
            return null;
        }

        // Build ctor arg expressions / コンストラクター引数式を構築する
        var ctorArgs = BuildConverterCtorArgs(compilation, attr, converterType, leadingCtorArgs);

        // Determine size / コンバーターのサイズ種別と定数サイズを決定する
        // The first converter ctor arg defines the field extent by convention (int = length itself,
        // string = format whose length is the byte size, e.g. FastDateTimeConverter).
        // 規約によりコンバーターの第1引数がフィールドの大きさを決める（int は長さそのもの、
        // string は書式でその長さがバイトサイズ。例: FastDateTimeConverter）。
        TypedConstant? firstConverterArg = attr.ConstructorArguments.Length > leadingCtorArgs
            ? attr.ConstructorArguments[leadingCtorArgs]
            : null;
        var (sizeKind, constSize) = DetermineConverterSize(converterType, firstConverterArg);
        if ((constSize % 2 != 0) && (constSize is not null) && (converterFqn == FastUnicodeConverterFullyQualifiedName))
        {
            errors.Add(new DiagnosticInfo(Diagnostics.OddUnicodeLength, syntax.Identifier.GetLocation(), methodSymbol.Name, targetProp.Name));
            return null;
        }

        var fieldName = $"Converter0_{propertyIndex}"; // MethodIndex will be fixed in MapperSourceBuilder / メソッドインデックスはソースビルダーで確定される
        var converterCall = new ConverterCallModel(
            converterFqn,
            fieldName,
            new EquatableArray<string>(ctorArgs),
            sizeKind,
            constSize);

        // Size 0 = statically unknown (SBM0303): the member is excluded from layout validation and the
        // emitted code falls back to the converter's runtime Size for the slice length.
        // Size 0 = 静的に不明 (SBM0303): レイアウト検証から除外され、生成コードのスライス長は
        // コンバーターの実行時 Size にフォールバックする。
        var size = constSize ?? 0;

        // Read returns Nullable<T> while the property is the non-nullable T
        // (e.g. BooleanConverter.Read is bool? but the property is bool) → append .GetValueOrDefault().
        // Read が Nullable<T> を返しプロパティが非 nullable の T の場合
        // （例: BooleanConverter.Read は bool? だがプロパティは bool）→ .GetValueOrDefault() を付与する。
        return new MemberMappingModel(targetProp.Name, offset, size, converterCall, readValueOrDefault);
    }

    // True when the type carries any class-level [Map...Member] attribute (used to warn under [Map]).
    // 型にクラスレベルの [Map...Member] 属性があるか（[Map] 下での警告に使用）。
    private static bool HasMemberMappingAttribute(ITypeSymbol type, INamedTypeSymbol propertyAttrBase) =>
        type.GetAttributes().Any(a => a.AttributeClass?.FindConverterAttributeBase(propertyAttrBase) is not null);

    // True when any property of the type carries a converter attribute (used to warn under [MapProfile]).
    // 型のいずれかのプロパティにコンバーター属性があるか（[MapProfile] 下での警告に使用）。
    private static bool HasPropertyMappingAttribute(ITypeSymbol type, INamedTypeSymbol propertyAttrBase) =>
        type.GetPropertiesWithBase()
            .Any(p => p.GetAttributes(inherit: true).Any(a => a.AttributeClass?.FindConverterAttributeBase(propertyAttrBase) is not null));

    // Checks [ConverterSupportedTypes] on the attribute class against the target property type.
    // Returns false (and adds SBM0203) when the type is not supported.
    // 属性クラスの [ConverterSupportedTypes] をターゲットプロパティ型と照合する。
    // 型が非対応の場合は false を返し SBM0203 を追加する。
    private static bool CheckSupportedTypes(
        INamedTypeSymbol attrClass,
        ITypeSymbol propType,
        ITypeSymbol? valueType,
        MethodDeclarationSyntax syntax,
        IMethodSymbol methodSymbol,
        IPropertySymbol prop,
        List<DiagnosticInfo> errors)
    {
        // [ConverterSupportedTypes] lives on the abstract base shared by the property and member forms,
        // so walk the base chain to find it. / [ConverterSupportedTypes] はプロパティ版とメンバー版が共有する
        // 抽象ベースに付くため、基底チェーンを辿って探す。
        AttributeData? supportedAttr = null;
        for (var current = (INamedTypeSymbol?)attrClass; (current is not null) && (supportedAttr is null); current = current.BaseType)
        {
            supportedAttr = current.GetAttributes()
                .FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == ConverterSupportedTypesAttributeName);
        }

        if (supportedAttr is null)
        {
            // No restriction declared — always allowed / 制限なし — 常に許可
            return true;
        }

        // Fixed type list: property type must be in Types[] / 固定型リスト: プロパティ型が Types[] に含まれている必要がある
        if (!supportedAttr.TryGetConstructorArgument(0, out var supportedTypes) || (supportedTypes.Kind != TypedConstantKind.Array))
        {
            return true;
        }

        var allowedTypes = supportedTypes.Values.Select(static x => x.Value).OfType<ITypeSymbol>().ToList();
        if (allowedTypes.Any(x => SymbolEqualityComparer.Default.Equals(x, propType)) &&
            IsSupportedTypeArgument(attrClass, valueType, allowedTypes))
        {
            return true;
        }

        errors.Add(new DiagnosticInfo(Diagnostics.UnsupportedBinaryType, syntax.Identifier.GetLocation(), methodSymbol.Name, prop.Name));
        return false;
    }

    // The type argument of the attribute (e.g. T of [MapBinary<T>]) can differ from the property type, so it is
    // checked too when it is the type the converter reads and writes.
    // 属性の型引数（例: [MapBinary<T>] の T）はプロパティ型と違ってもよいため、コンバーターが読み書きする型であれば
    // 型引数も検証する。
    private static bool IsSupportedTypeArgument(INamedTypeSymbol attrClass, ITypeSymbol? valueType, IEnumerable<ITypeSymbol> allowedTypes)
    {
        if ((valueType is null) || (attrClass.TypeArguments.Length != 1))
        {
            return true;
        }

        var typeArgument = attrClass.TypeArguments[0];
        return !SymbolEqualityComparer.Default.Equals(UnwrapNullable(valueType), typeArgument) ||
               allowedTypes.Any(x => SymbolEqualityComparer.Default.Equals(UnwrapNullable(x), typeArgument));
    }

    private static ITypeSymbol UnwrapNullable(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } named ? named.TypeArguments[0] : type;

    // leadingCtorArgs is the number of leading attribute ctor args that are not converter positional args:
    // 1 for property attributes (offset), 2 for member attributes (member name, offset).
    // leadingCtorArgs はコンバーターの位置引数ではない先頭の属性コンストラクター引数の数:
    // プロパティ属性は 1（オフセット）、メンバー属性は 2（メンバー名・オフセット）。
    private static List<string> BuildConverterCtorArgs(
        Compilation compilation,
        AttributeData attr,
        ITypeSymbol converterType,
        int leadingCtorArgs)
    {
        // Collect ctor args from attribute: skip the leading non-converter args / 属性からコンストラクター引数を収集する（先頭の非コンバーター引数はスキップ）
        var args = new List<string>();
        for (var i = leadingCtorArgs; i < attr.ConstructorArguments.Length; i++)
        {
            args.Add(attr.ConstructorArguments[i].ToLiteralExpression());
        }

        // Build lookup of named arguments (user-specified) / ユーザー指定の名前付き引数のルックアップを構築する
        var namedArgs = new Dictionary<string, string>();
        foreach (var na in attr.NamedArguments)
        {
            namedArgs[na.Key] = na.Value.ToLiteralExpression();
        }

        // Build lookup of attribute property defaults from attribute class property initializers
        // 属性クラスのプロパティイニシャライザーからデフォルト値のルックアップを構築する
        var attrPropDefaults = GetAttributePropertyDefaults(compilation, attr.AttributeClass);

        if (converterType is INamedTypeSymbol namedConverter)
        {
            var ctor = namedConverter.InstanceConstructors.FirstOrDefault(c => c.DeclaredAccessibility == Accessibility.Public);
            if (ctor is not null)
            {
                // Map converter ctor params (skip already-covered positional params)
                // コンバーターのコンストラクターパラメーターをマップする（位置引数で既に埋まっているものはスキップ）
                // The leading args (offset, and member name for member attributes) are skipped above, so the
                // remaining attribute ctor args already fill the first converter params.
                // 先頭引数（オフセット、メンバー属性ではメンバー名）は上でスキップ済みのため、残りの属性
                // コンストラクター引数が先頭のコンバーターパラメーターを埋めている。
                var coveredCount = attr.ConstructorArguments.Length - leadingCtorArgs; // number of converter ctor params already filled / 埋め済みのコンバーターコンストラクターパラメーター数
                for (var i = coveredCount; i < ctor.Parameters.Length; i++)
                {
                    var param = ctor.Parameters[i];
                    var pascalName = param.Name.Length > 0
                        ? param.Name.Substring(0, 1).ToUpperInvariant() + param.Name.Substring(1)
                        : param.Name;

                    // 1) User-specified named argument (pascal or camel) / ユーザー指定の名前付き引数（パスカルケースまたはキャメルケース）
                    if (namedArgs.TryGetValue(pascalName, out var val) || namedArgs.TryGetValue(param.Name, out val))
                    {
                        args.Add(val);
                        continue;
                    }

                    // 2) Attribute property default value / 属性プロパティのデフォルト値
                    if (attrPropDefaults.TryGetValue(pascalName, out val))
                    {
                        args.Add(val);
                        continue;
                    }

                    // 3) Converter ctor parameter explicit default / コンバーターコンストラクターパラメーターの明示的デフォルト値
                    args.Add(GetDefaultLiteral(param));
                }
            }
        }

        return args;
    }

    // Reads the default values from attribute class property initializers.
    // Returns pascal-cased property name → C# literal expression.
    // The options are declared on the abstract base shared by the property and member forms, so walk the
    // base chain; a derived declaration wins over a base one.
    // Initializer syntax is only available when the attribute class is part of this compilation
    // (user-defined converter attributes); the initializer is evaluated to a constant and emitted as a
    // fully-qualified literal, because raw syntax text (e.g. "Padding.Right") would not resolve in the
    // generated file, which has no using directives. Non-constant initializers fall back to the
    // converter ctor parameter default.
    // 属性クラスのプロパティイニシャライザーからデフォルト値を読み取る。
    // パスカルケースのプロパティ名 → C# リテラル式 の辞書を返す。
    // オプションはプロパティ版とメンバー版が共有する抽象ベースに宣言されるため基底チェーンを辿る。
    // 派生側の宣言が基底側より優先される。
    // イニシャライザー構文が得られるのは属性クラスが同一コンパイル内にある場合（ユーザー定義の
    // コンバーター属性）のみ。生成ファイルには using が無く生の構文テキスト（例: "Padding.Right"）は
    // 解決できないため、イニシャライザーを定数として評価し完全修飾リテラルで出力する。
    // 定数評価できないイニシャライザーはコンバーターのコンストラクター既定値にフォールバックする。
    private static Dictionary<string, string> GetAttributePropertyDefaults(Compilation compilation, INamedTypeSymbol? attrClass)
    {
        var result = new Dictionary<string, string>();

        for (var current = attrClass; current is not null; current = current.BaseType)
        {
            foreach (var member in current.GetMembers())
            {
                if (member is not IPropertySymbol prop)
                {
                    continue;
                }

                if (prop.IsStatic || (prop.DeclaredAccessibility != Accessibility.Public))
                {
                    continue;
                }

                if (result.ContainsKey(prop.Name))
                {
                    continue; // derived declaration already recorded / 派生側の宣言を記録済み
                }

                foreach (var syntaxRef in prop.DeclaringSyntaxReferences)
                {
                    var node = syntaxRef.GetSyntax();
                    if (node is not PropertyDeclarationSyntax { Initializer.Value: { } initializer })
                    {
                        continue;
                    }

                    if (compilation.ContainsSyntaxTree(node.SyntaxTree))
                    {
                        var constantValue = compilation.GetSemanticModel(node.SyntaxTree).GetConstantValue(initializer);
                        if (constantValue.HasValue)
                        {
                            result[prop.Name] = FormatConstantLiteral(constantValue.Value, prop.Type);
                        }
                    }

                    break;
                }
            }
        }

        return result;
    }

    // Formats a constant value of the given type as a fully-qualified C# literal expression.
    // 指定型の定数値を完全修飾の C# リテラル式として整形する。
    private static string FormatConstantLiteral(object? value, ITypeSymbol type)
    {
        if (value is null)
        {
            return "null";
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            return CSharpLiteral.FormatEnum(type, value) ?? "default";
        }

        return value is byte bt ? $"(byte)0x{bt:X2}" : CSharpLiteral.Format(value) ?? "default";
    }

    private static string GetDefaultLiteral(IParameterSymbol param) =>
        param.HasExplicitDefaultValue && (param.Type.SpecialType == SpecialType.System_Byte) && (param.ExplicitDefaultValue is byte bt)
            ? $"(byte)0x{bt:X2}"
            : param.GetDefaultValueExpression() ?? "default";

    private static (SizeKind SizeKind, int? ConstSize) DetermineConverterSize(ITypeSymbol converterType, TypedConstant? firstConverterArg)
    {
        if (converterType is not INamedTypeSymbol namedConverter)
        {
            return (SizeKind.Instance, null);
        }

        // Check for const Size field or static readonly Size field
        // const の Size フィールドまたは static readonly の Size フィールドを確認する
        foreach (var member in namedConverter.GetMembers("Size"))
        {
            if (member is IFieldSymbol field)
            {
                if (field.IsConst && field.HasConstantValue)
                {
                    return (SizeKind.Const, Convert.ToInt32(field.ConstantValue, System.Globalization.CultureInfo.InvariantCulture));
                }

                // static readonly int Size = Unsafe.SizeOf<T>() - value not known at compile time
                // static readonly int Size = Unsafe.SizeOf<T>() — コンパイル時には値が不明
                // For generic converters (e.g. BinaryConverter<int>), resolve the type argument size if possible
                // ジェネリックコンバーター（例: BinaryConverter<int>）の場合、型引数のサイズをヘルパーで解決する
                if (field.IsStatic && field.IsReadOnly)
                {
                    if (namedConverter.IsGenericType && (namedConverter.TypeArguments.Length == 1))
                    {
                        var typeArg = namedConverter.TypeArguments[0];
                        if (typeArg.TryGetUnmanagedSize(out var knownSize))
                        {
                            return (SizeKind.Const, knownSize);
                        }
                    }

                    return (SizeKind.StaticMember, null);
                }
            }

            if (member is IPropertySymbol { IsStatic: false })
            {
                // Instance Size property — derive the value from the first converter ctor arg
                // インスタンス Size プロパティ — コンバーター第1引数から値を導出する
                return (SizeKind.Instance, ResolveFirstArgSize(firstConverterArg));
            }
        }

        // Fallback: use first ctor arg as size / フォールバック: コンストラクター引数の先頭をサイズとして使用する
        return (SizeKind.Instance, ResolveFirstArgSize(firstConverterArg));
    }

    // First-converter-arg size convention: an int is the length itself; a string is a format whose
    // length equals the byte size (e.g. FastDateTimeConverter's "yyyyMMdd" → 8). Anything else is
    // statically unknown (SBM0303 is reported and layout validation skips the member).
    // コンバーター第1引数のサイズ規約: int は長さそのもの、string は書式でその長さがバイトサイズ
    // （例: FastDateTimeConverter の "yyyyMMdd" → 8）。それ以外は静的に不明
    // （SBM0303 を報告しレイアウト検証はスキップされる）。
    private static int? ResolveFirstArgSize(TypedConstant? firstConverterArg) => firstConverterArg?.Value switch
    {
        int length => length,
        string format => format.Length,
        _ => null
    };

    private readonly record struct MappingTarget(SemanticModel SemanticModel, int Position, MapperKind Kind, MapperShape Shape)
    {
        public bool CanMap(IPropertySymbol property)
        {
            if (property.IsStatic || !SemanticModel.IsAccessible(Position, property))
            {
                return false;
            }

            if (Kind == MapperKind.Writer)
            {
                return (property.GetOwnOrInheritedGetMethod() is { } getter) && SemanticModel.IsAccessible(Position, getter) && !IsObsoleteError(getter);
            }

            return (property.GetOwnOrInheritedSetMethod() is { IsInitOnly: false } setter) && SemanticModel.IsAccessible(Position, setter) && !IsObsoleteError(setter) &&
                   !((Shape == MapperShape.NewInstance) && property.IsRequired);
        }

        public bool FitsConverter(Compilation compilation, IMethodSymbol? readMethod, IMethodSymbol? writeMethod, ITypeSymbol propertyType, bool readValueOrDefault)
        {
            if (Kind == MapperKind.Writer)
            {
                return (writeMethod is { Parameters.Length: 2 }) &&
                       compilation.ClassifyCommonConversion(propertyType, writeMethod.Parameters[1].Type).IsImplicit;
            }

            if (readMethod is null)
            {
                return false;
            }

            var readType = readValueOrDefault ? ((INamedTypeSymbol)readMethod.ReturnType).TypeArguments[0] : readMethod.ReturnType;
            return compilation.ClassifyCommonConversion(readType, propertyType).IsImplicit;
        }
    }

    private static void ResolveLayout(
        List<MemberMappingModel> members,
        List<TypeMappingModel> typeMappings,
        bool validateLayout,
        string typeName,
        string methodName,
        int mapSize,
        MethodDeclarationSyntax syntax,
        List<DiagnosticInfo> errors)
    {
        // Sort members by offset / メンバーをオフセット順にソートする
        members.Sort((a, b) => a.Offset.CompareTo(b.Offset));
        typeMappings.Sort((a, b) => a.Offset.CompareTo(b.Offset));

        // SBM0303: a member without a statically-known size participates as zero-width below, so the
        // overlap/size checks cannot cover it — make the gap visible instead of staying silent.
        // SBM0303: サイズが静的に不明なメンバーは以降の検査に幅0で参加するため、重複・サイズ検査の
        // 対象外になる — 黙ってスキップせず警告で可視化する。
        if (validateLayout)
        {
            foreach (var member in members)
            {
                if (!member.Converter.ConstSize.HasValue)
                {
                    errors.Add(new DiagnosticInfo(Diagnostics.UnknownMemberSize, syntax.Identifier.GetLocation(), $"{methodName}, {member.PropertyName}"));
                }
            }
        }

        var allRanges = members.Select(m => (m.Offset, m.Size))
            .Concat(typeMappings.Select(t => (t.Offset, t.Size)))
            .OrderBy(r => r.Offset)
            .ToList();

        // SBM0301: Validate no negative offset or length / 負のオフセット・長さを検証する
        foreach (var (offset, size) in allRanges)
        {
            if ((offset < 0) || (size < 0))
            {
                errors.Add(new DiagnosticInfo(Diagnostics.InvalidOffset, syntax.Identifier.GetLocation(), methodName, typeName));
                break;
            }
        }

        // SBM0304: Validate overlap / 範囲の重複を検証する
        if (validateLayout)
        {
            for (var i = 0; i < allRanges.Count - 1; i++)
            {
                var end = allRanges[i].Offset + allRanges[i].Size;
                if (end > allRanges[i + 1].Offset)
                {
                    errors.Add(new DiagnosticInfo(Diagnostics.RangeOverlap, syntax.Identifier.GetLocation(), typeName));
                }
            }
        }

        // SBM0302: Validate that no mapping exceeds Map(size) / Map(size) を超えるマッピングがないか検証する
        if (allRanges.Count > 0)
        {
            var maxEnd = allRanges.Max(static r => r.Offset + r.Size);
            if (maxEnd > mapSize)
            {
                errors.Add(new DiagnosticInfo(Diagnostics.LayoutExceedsSize, syntax.Identifier.GetLocation(), typeName));
            }
        }
    }

    // ReSharper disable once ParameterTypeCanBeEnumerable.Local
    private static void ApplyAutoFill(
        List<MemberMappingModel> members,
        List<TypeMappingModel> typeMappings,
        int mapSize,
        byte fillerByte)
    {
        var covered = members.Select(m => (Start: m.Offset, End: m.Offset + m.Size))
            .Concat(typeMappings.Select(t => (Start: t.Offset, End: t.Offset + t.Size)))
            .OrderBy(static r => r.Start)
            .ToList();

        var fills = new List<TypeMappingModel>();
        var pos = 0;
        foreach (var (start, end) in covered)
        {
            if (pos < start)
            {
                fills.Add(new TypeMappingModel(pos, start - pos, TypeMappingKind.Filler, new EquatableArray<byte>([]), fillerByte));
            }
            if (end > pos)
            {
                pos = end;
            }
        }
        if (pos < mapSize)
        {
            fills.Add(new TypeMappingModel(pos, mapSize - pos, TypeMappingKind.Filler, new EquatableArray<byte>([]), fillerByte));
        }

        if (fills.Count > 0)
        {
            typeMappings.AddRange(fills);
            typeMappings.Sort(static (a, b) => a.Offset.CompareTo(b.Offset));
        }
    }
}
