namespace Smart.IO.ByteMapper.Generator;

using Microsoft.CodeAnalysis;

using SourceGenerateHelper;

internal static class Diagnostics
{
    // Method definition (00xx)

    public static DiagnosticDescriptor InvalidMethodDefinition { get; } = new(
        id: "SBM0001",
        title: "Invalid method definition",
        messageFormat: "[ByteReader]/[ByteWriter] method must be static partial without an implementation. method=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor InvalidMethodSignature { get; } = new(
        id: "SBM0002",
        title: "Unsupported method signature",
        messageFormat: "[ByteReader]/[ByteWriter] method signature is not supported. method=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor InvalidContainingType { get; } = new(
        id: "SBM0003",
        title: "Containing type must be partial",
        messageFormat: "[ByteReader]/[ByteWriter] method must be in types that are all partial and not file-local. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    // Type (01xx)

    public static DiagnosticDescriptor TargetNotInstantiatable { get; } = new(
        id: "SBM0101",
        title: "Target type is not instantiatable",
        messageFormat: "Target type cannot be created (it needs a parameterless constructor the mapper class can call, [SetsRequiredMembers] for required members, and a non-abstract class or a struct). method=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor ConflictingMapAttributes { get; } = new(
        id: "SBM0102",
        title: "Conflicting map attributes",
        messageFormat: "[Map] and [MapProfile] cannot be combined. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor ProfileMissingMapAttribute { get; } = new(
        id: "SBM0103",
        title: "Profile type missing [MapProfile] or [Map] attribute",
        messageFormat: "Profile type must have [MapProfile] or [Map] attribute. method=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor MissingMapAttribute { get; } = new(
        id: "SBM0104",
        title: "Target type missing [Map] attribute",
        messageFormat: "Target type has no [Map] attribute. method=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    // Member (02xx)

    public static DiagnosticDescriptor ProfilePropertyNotFound { get; } = new(
        id: "SBM0201",
        title: "Profile property not found in target",
        messageFormat: "Property is not found in the target type. method=[{0}], property=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor UnmappableProperty { get; } = new(
        id: "SBM0202",
        title: "Property cannot be mapped",
        messageFormat: "Property cannot be read or written by the mapper (static, inaccessible, init-only, required, obsolete as an error, or without the accessor). method=[{0}], property=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor UnsupportedBinaryType { get; } = new(
        id: "SBM0203",
        title: "Unsupported member type",
        messageFormat: "Member type, or the type argument of the mapping attribute, is not supported by the attribute. method=[{0}], property=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor ConverterContractMismatch { get; } = new(
        id: "SBM0204",
        title: "Converter contract mismatch",
        messageFormat: "Converter does not satisfy the contract. method=[{0}], property=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor PropertyMappingIgnoredUnderProfile { get; } = new(
        id: "SBM0205",
        title: "Property mapping is ignored",
        messageFormat: "Property-level mapping is ignored under [MapProfile]. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor MemberAttributeRequiresProfile { get; } = new(
        id: "SBM0206",
        title: "Member mapping requires [MapProfile]",
        messageFormat: "Member-mapping attributes are ignored under [Map]. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    // Layout (03xx)

    public static DiagnosticDescriptor InvalidOffset { get; } = new(
        id: "SBM0301",
        title: "Offset or length is negative",
        messageFormat: "Offset or length must not be negative. method=[{0}], property=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor LayoutExceedsSize { get; } = new(
        id: "SBM0302",
        title: "Layout exceeds Map size",
        messageFormat: "Layout exceeds [Map] size. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor UnknownMemberSize { get; } = new(
        id: "SBM0303",
        title: "Unknown member size",
        messageFormat: "Member size is not statically known. member=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor RangeOverlap { get; } = new(
        id: "SBM0304",
        title: "Range overlap",
        messageFormat: "Layout ranges overlap. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor OddUnicodeLength { get; } = new(
        id: "SBM0305",
        title: "UTF-16 length is odd",
        messageFormat: "Length of UTF-16 text must be even. method=[{0}], property=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    // Generation (04xx)

    public static DiagnosticDescriptor HintNameCollision { get; } = new(
        id: "SBM0401",
        title: "Type name differs only in case",
        messageFormat: "Type name differs only in case from another type, and its source is not generated. type=[{0}], other=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);
}
