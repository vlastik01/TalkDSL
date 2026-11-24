using System.Text;
using St2Native.Core.Ast;
using St2Native.Core.Emitters;

namespace St2Native.Core.Project;

public class SmallSharpProjectDefinition
{
    public string ProjectClassName { get; set; } = string.Empty;
    public string Name { get; set; } = "SmallSharpApp";
    public string EntryClass { get; set; } = string.Empty;
    public List<string> Packages { get; set; } = new();
    public List<string> Targets { get; set; } = new() { "swift", "kotlin", "csharp", "csharpDesktop" };
    public List<string> ExcludeProtocols { get; set; } = new() { "tests", "dev-playground", "examples", "project-spec" };
    public List<string> InteropLibraries { get; set; } = new();
    public List<string> Assets { get; set; } = new();
    public string SourceFilePath { get; set; } = string.Empty;
}

public class ExtractionDiagnostic
{
    public string Kind { get; set; } = "Info";
    public string Item { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}

public class ResolvedProjectSpec
{
    public SmallSharpProjectDefinition Definition { get; set; } = new();
    public List<ClassNode> Classes { get; set; } = new();
    public List<MethodNode> Methods { get; set; } = new();
    public List<InteropLibrary> RequiredLibraries { get; set; } = new();
    public List<string> ResolvedAssets { get; set; } = new();
    public List<string> PrunedClasses { get; set; } = new();
    public List<string> PrunedMethods { get; set; } = new();
    public List<ExtractionDiagnostic> Diagnostics { get; set; } = new();
    public bool UsesAsync { get; set; }

    public string BuildSummaryReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== Extracted Project: {Definition.Name} (Entry: {Definition.EntryClass}) ===");
        sb.AppendLine($"Included Classes ({Classes.Count}): {string.Join(", ", Classes.Select(c => c.Name))}");
        sb.AppendLine($"Included Methods ({Methods.Count}): {string.Join(", ", Methods.Select(m => $"{m.ClassName}>>{m.Selector}"))}");
        sb.AppendLine($"Async Runtime Required: {(UsesAsync ? "Yes (Task / Cmd / Http)" : "No")}");
        sb.AppendLine($"Required Libraries ({RequiredLibraries.Count}): {(RequiredLibraries.Count == 0 ? "None" : string.Join(", ", RequiredLibraries.Select(l => $"{l.Name} ({l.Kind})")))}");
        sb.AppendLine($"Bundled Assets ({ResolvedAssets.Count}): {(ResolvedAssets.Count == 0 ? "None" : string.Join(", ", ResolvedAssets))}");
        sb.AppendLine($"Pruned Dev Classes ({PrunedClasses.Count}): {(PrunedClasses.Count == 0 ? "None" : string.Join(", ", PrunedClasses))}");
        sb.AppendLine($"Pruned Dev Methods ({PrunedMethods.Count}): {(PrunedMethods.Count == 0 ? "None" : string.Join(", ", PrunedMethods))}");
        return sb.ToString();
    }
}
