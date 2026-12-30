namespace Smart.IO.ByteMapper.AspNetCore.Generator;

using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using Smart.IO.ByteMapper.AspNetCore.Generator.Models;

using SourceGenerateHelper;

// Incremental generator orchestrator. Parsing lives in ByteMapperAspNetCoreModelBuilder and source
// emission in ByteMapperAspNetCoreSourceBuilder; this type only wires the pipeline.
[Generator]
public sealed class ByteMapperAspNetCoreGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var parsed = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ByteMapperAspNetCoreModelBuilder.ByteMapperEndpointAttributeName,
                static (s, _) => s is ClassDeclarationSyntax,
                static (ctx, _) => ByteMapperAspNetCoreModelBuilder.ParseEndPoints(ctx));

        var collected = parsed.Collect();
        context.ReportDiagnostics(collected
            .SelectMany(static (results, _) => results.SelectDiagnostics()
                .Concat(FindHintNameCollisions(results).Values.Select(static x => new DiagnosticInfo(Diagnostics.HintNameCollision, null, TrimGlobal(x.Item.ClassFullName), TrimGlobal(x.Other.ClassFullName))))
                .Concat(SelectDuplicates(SelectEndPoints(results)))
                .Distinct()));

        var endPoints = collected.SelectMany(static (results, _) => SelectEndPoints(results));

        // 生成は per-endPoint（1 endPoint = 1 ファイル）
        context.RegisterSourceOutput(
            endPoints,
            static (spc, ep) => Execute(spc, ep));

        // ブートストラップは全 endPoint の集約なので Collect のまま単一出力
        context.RegisterSourceOutput(
            endPoints.Collect(),
            static (spc, items) => ExecuteBootstrap(spc, items));
    }

    private static IEnumerable<EndPointModel> SelectEndPoints(ImmutableArray<Result<EndPointCollection>> results)
    {
        var collisions = FindHintNameCollisions(results);
        var emitted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ep in results.SelectValue().SelectMany(static x => x.EndPoints))
        {
            if (!collisions.ContainsKey(ep.HintName) && emitted.Add(ep.HintName))
            {
                yield return ep;
            }
        }
    }

    private static IReadOnlyDictionary<string, (EndPointModel Item, EndPointModel Other)> FindHintNameCollisions(ImmutableArray<Result<EndPointCollection>> results) =>
        HintNameBuilder.FindCollisions(results.SelectValue().SelectMany(static x => x.EndPoints), static x => x.HintName);

    private static IEnumerable<IGrouping<(string Entity, string? Profile), EndPointModel>> GroupByEntity(IEnumerable<EndPointModel> endPoints) =>
        endPoints.GroupBy(static x => (x.EntityTypeFqn, x.ProfileTypeFqn));

    private static IEnumerable<DiagnosticInfo> SelectDuplicates(IEnumerable<EndPointModel> endPoints)
    {
        foreach (var group in GroupByEntity(endPoints))
        {
            var first = group.First();
            foreach (var ep in group.Skip(1))
            {
                yield return new DiagnosticInfo(Diagnostics.DuplicateBinding, null, TrimGlobal(ep.ClassFullName), TrimGlobal(first.ClassFullName), TrimGlobal(ep.EntityTypeFqn));
            }
        }
    }

    private static string TrimGlobal(string name) =>
        name.StartsWith("global::", StringComparison.Ordinal) ? name.Substring("global::".Length) : name;

    private static void Execute(SourceProductionContext spc, EndPointModel ep)
    {
        using var builder = new SourceBuilder();
        ByteMapperAspNetCoreSourceBuilder.BuildBinding(builder, ep);
        spc.AddSource(ep.HintName, builder);
    }

    private static void ExecuteBootstrap(
        SourceProductionContext spc,
        ImmutableArray<EndPointModel> endPoints)
    {
        if (endPoints.IsDefaultOrEmpty)
        {
            return;
        }

        using var builder = new SourceBuilder();
        ByteMapperAspNetCoreSourceBuilder.BuildBootstrap(builder, [.. GroupByEntity(endPoints).Select(static x => x.First())]);
        spc.AddSource("__ByteMapperAspNetCoreBootstrap.g.cs", builder);
    }
}
