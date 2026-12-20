using St2Native.Core.AppIr;
using St2Native.Core.Emitters;
using St2Native.Core.Primitives;
using St2Native.Core.Workspace;

namespace St2Native.Core.AppIrBridge;

public sealed record AppIrEmitResult(string OutputDirectory, string? GeneratedDirectory, int SupportFilesCopied, string Summary);

/// <summary>AppIr document operations shared by the CLI and the migration dashboard.</summary>
public static class AppIrPipeline
{
    /// <summary>Structural checks, primitive-contract checks and a dry-run print to TalkDSL.</summary>
    public static IReadOnlyList<AppIrDiagnostic> Validate(AppIrDocument doc, CanonicalPrimitiveCatalog? catalog = null)
    {
        var diags = AppIrDocumentValidator.Validate(doc)
            .Concat(AppIrPrimitiveLinker.Link(doc, catalog ?? CanonicalPrimitiveCatalog.BuiltIn))
            .ToList();
        if (diags.Any(d => d.IsError)) return diags;
        try
        {
            foreach (var file in doc.Files) AppIrToTalkDsl.PrintFile(file, doc);
        }
        catch (InvalidOperationException ex)
        {
            diags.Add(new AppIrDiagnostic("APPIR090", ex.Message, true));
        }
        return diags;
    }

    /// <summary>Writes the project's support files and the document's <c>.st</c> files; returns the <c>.st</c> paths.</summary>
    public static IReadOnlyList<string> WriteTalkDsl(AppIrDocument doc, string documentPath, string outputDirectory, out int supportFilesCopied)
    {
        var outDir = Path.GetFullPath(outputDirectory);
        supportFilesCopied = AppIrToTalkDsl.FindSupportRoot(doc, documentPath) is { } supportRoot
            ? AppIrToTalkDsl.CopySupportFiles(supportRoot, outDir)
            : 0;
        return AppIrToTalkDsl.WriteProject(doc, outDir);
    }

    /// <summary>Prints the document to TalkDSL and writes a MAUI app that runs that TalkDSL.</summary>
    public static AppIrMauiResult WriteMaui(AppIrDocument doc, string documentPath, string outputDirectory)
        => AppIrToMaui.WriteProject(doc, documentPath, outputDirectory);

    /// <summary>Prints the document to TalkDSL in <paramref name="outputDirectory"/> and runs the native emitters there.</summary>
    public static AppIrEmitResult Emit(AppIrDocument doc, string documentPath, string outputDirectory,
        NativeEmissionMode mode = NativeEmissionMode.Existing, StandaloneArchitecture architecture = StandaloneArchitecture.Mvu)
    {
        var outDir = Path.GetFullPath(outputDirectory);
        WriteTalkDsl(doc, documentPath, outDir, out var copied);
        var workspace = new SmalltalkWorkspace(outDir) { EmissionMode = mode, StandaloneArchitecture = architecture };
        workspace.RebuildAllTargets();
        if (workspace.LastResolvedSpec is { } spec)
        {
            var generated = Path.Combine(outDir, "Generated", spec.Definition.Name);
            return new AppIrEmitResult(outDir, generated, copied, spec.BuildSummaryReport());
        }
        return new AppIrEmitResult(outDir, null, copied, $"Built {workspace.Classes.Count} class(es); no project spec found in {outDir}.");
    }
}
