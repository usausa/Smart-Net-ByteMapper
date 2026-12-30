namespace Smart.IO.ByteMapper.Generator;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Smart.IO.ByteMapper.Generator.Models;

using SourceGenerateHelper;

[Generator]
public sealed class ByteMapperGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var readers = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ByteMapperModelBuilder.ByteReaderAttributeName,
                static (s, _) => s is MethodDeclarationSyntax,
                static (ctx, _) => ByteMapperModelBuilder.Parse(ctx, MapperKind.Reader))
            .Collect();

        var writers = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ByteMapperModelBuilder.ByteWriterAttributeName,
                static (s, _) => s is MethodDeclarationSyntax,
                static (ctx, _) => ByteMapperModelBuilder.Parse(ctx, MapperKind.Writer))
            .Collect();

        var methods = readers.Combine(writers)
            .Select(static (t, _) => t.Left.AddRange(t.Right));

        context.ReportDiagnostics(methods.SelectMany(static (results, _) => SelectDiagnostics(results)));

        var groups = methods.SelectMany(static (results, _) => SelectClasses(results));
        context.RegisterSourceOutput(
            groups,
            static (spc, group) => Execute(spc, group));
    }

    private static IEnumerable<DiagnosticInfo> SelectDiagnostics(ImmutableArray<Result<MapperMethodModel>> results) =>
        results.SelectDiagnostics()
            .Concat(results.SelectValue().SelectMany(static x => x.Diagnostics))
            .Concat(FindHintNameCollisions(results).Values.Select(static x => new DiagnosticInfo(Diagnostics.HintNameCollision, null, x.Item.TypeName, x.Other.TypeName)))
            .Distinct();

    private static ImmutableArray<ClassModel> SelectClasses(ImmutableArray<Result<MapperMethodModel>> results)
    {
        var collisions = FindHintNameCollisions(results);
        return results.SelectValue()
            .Where(x => !collisions.ContainsKey(x.HintName))
            .GroupBy(static x => x.HintName)
            .Select(static x => new ClassModel(x.Key, new EquatableArray<MapperMethodModel>(x)))
            .ToImmutableArray();
    }

    private static IReadOnlyDictionary<string, (MapperMethodModel Item, MapperMethodModel Other)> FindHintNameCollisions(ImmutableArray<Result<MapperMethodModel>> results) =>
        HintNameBuilder.FindCollisions(results.SelectValue(), static x => x.HintName);

    private static void Execute(SourceProductionContext context, ClassModel group)
    {
        context.CancellationToken.ThrowIfCancellationRequested();

        using var builder = new SourceBuilder();
        ByteMapperSourceBuilder.Build(builder, group.Methods.ToList());

        context.AddSource(group.HintName, builder);
    }
}
