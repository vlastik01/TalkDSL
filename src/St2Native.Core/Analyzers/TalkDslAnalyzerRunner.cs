using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using TalkDSL.Analyzers;

namespace St2Native.Core.Analyzers;

public sealed record TalkDslAnalyzerResult(
    ImmutableArray<Diagnostic> CompilerErrors,
    ImmutableArray<Diagnostic> AnalyzerDiagnostics);

/// <summary>
/// Runs <see cref="TalkDslGuardrailAnalyzer"/> against lowered C# source using Roslyn
/// <see cref="CompilationWithAnalyzers"/> and returns both compiler and TDSL001–TDSL004 diagnostics.
/// </summary>
public static class TalkDslAnalyzerRunner
{
    public static async Task<TalkDslAnalyzerResult> AnalyzeCSharpAsync(
        string csharpSource,
        string assemblyName = "TalkDSLAnalyzedAssembly",
        string filePath = "Generated.cs",
        CancellationToken cancellationToken = default)
    {
        var tree = CSharpSyntaxTree.ParseText(csharpSource, path: filePath, cancellationToken: cancellationToken);
        var references = CollectDefaultMetadataReferences();

        var compilation = CSharpCompilation.Create(
            assemblyName,
            new[] { tree },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var compilerErrors = compilation.GetDiagnostics(cancellationToken)
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();

        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new TalkDslGuardrailAnalyzer());
        var withAnalyzers = compilation.WithAnalyzers(analyzers);
        var analyzerDiags = await withAnalyzers.GetAnalyzerDiagnosticsAsync(cancellationToken).ConfigureAwait(false);

        return new TalkDslAnalyzerResult(compilerErrors, analyzerDiags);
    }

    private static List<MetadataReference> CollectDefaultMetadataReferences()
    {
        var refs = new List<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (asm.IsDynamic || string.IsNullOrWhiteSpace(asm.Location))
                continue;
            if (seen.Add(asm.Location))
                refs.Add(MetadataReference.CreateFromFile(asm.Location));
        }

        // Ensure System.Console, System.Net.Http, System.Security.Cryptography, and Microsoft.CSharp are always referenced.
        var trustedAssemblies = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (!string.IsNullOrWhiteSpace(trustedAssemblies))
        {
            foreach (var path in trustedAssemblies.Split(Path.PathSeparator))
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    continue;
                var fileName = Path.GetFileName(path);
                if ((fileName.Equals("Microsoft.CSharp.dll", StringComparison.OrdinalIgnoreCase) ||
                     fileName.Equals("System.Console.dll", StringComparison.OrdinalIgnoreCase) ||
                     fileName.Equals("System.Net.Http.dll", StringComparison.OrdinalIgnoreCase) ||
                     fileName.Equals("System.Security.Cryptography.dll", StringComparison.OrdinalIgnoreCase)) &&
                    seen.Add(path))
                    refs.Add(MetadataReference.CreateFromFile(path));
            }
        }

        return refs;
    }
}
