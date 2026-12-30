namespace Smart.IO.ByteMapper.Generator.Tests;

using System.Collections.Generic;

using Microsoft.CodeAnalysis;

using SourceGenerateHelper.Testing;

internal static class GeneratorTestHelper
{
    private static GeneratorTestRunner Runner => GeneratorTestRunner
        .For<ByteMapperGenerator>()
        .WithReference(typeof(MapAttribute).Assembly)
        .WithReference(typeof(MapFastDateTimeAttribute).Assembly)
        .WithDiagnosticPrefix("SBM");

    public static IReadOnlyList<Diagnostic> GetDiagnostics(string source) => Runner.GetDiagnostics(source);

    public static IReadOnlyList<Diagnostic> GetDiagnosticsAll(string source) => Runner.GetDiagnosticsAll(source);

    public static IReadOnlyList<string> GetProblemIds(string source) =>
        [.. Runner.GetProblems(source).Select(static x => x.Id)];

    public static string GetGeneratedText(string source) => Runner.Run(source).AllGeneratedText;

    public static IReadOnlyList<string> GetProblemIdsWithoutImplementationOutput(string source) =>
        [.. Runner.WithDisabledOutputs(IncrementalGeneratorOutputKind.Implementation).GetProblems(source).Select(static x => x.Id)];

    public static IncrementalRunResult RunIncremental(string source, string addedSource) =>
        Runner.WithTracking().RunIncremental(source, addedSource);

    public static IncrementalRunResult RunIncrementalEdit(string source, string editedSource) =>
        Runner.WithTracking().RunIncrementalEdit(source, editedSource);
}
