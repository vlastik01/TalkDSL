using System.Text;
using St2Native.Core.Interpreter;
using St2Native.Core.Parsing;
using St2Native.Core.Workspace;

namespace St2Native.Core.Migration.Maui;

public static class MauiMigrator
{
    public static MauiMigrationResult Migrate(string mauiProjectDir, string outputDir, bool buildNativeTargets = false)
    {
        var project = MauiProjectScanner.Scan(mauiProjectDir);
        var emitted = SmallSharpMvuEmitter.Emit(project);

        var fullOut = Path.GetFullPath(outputDir);
        var sharedDir = Path.Combine(fullOut, "Shared");
        var projectsDir = Path.Combine(fullOut, "Projects");
        Directory.CreateDirectory(sharedDir);
        Directory.CreateDirectory(projectsDir);

        var appStPath = Path.Combine(sharedDir, $"{project.ProjectName}.st");
        var projectsStPath = Path.Combine(projectsDir, "Projects.st");
        var reportPath = Path.Combine(fullOut, "MIGRATION_REPORT.md");

        File.WriteAllText(appStPath, emitted.AppStSource);
        File.WriteAllText(projectsStPath, emitted.ProjectsStSource);

        var result = new MauiMigrationResult
        {
            ProjectName = project.ProjectName,
            InputDirectory = project.RootDirectory,
            OutputDirectory = fullOut,
            EntryClassName = emitted.EntryClassName,
            ProjectManifestClassName = emitted.ProjectManifestClassName,
            ReportPath = reportPath,
            PagesMigrated = project.Pages.Count,
            PropertiesMigrated = emitted.PropertiesEmitted,
            CommandsMigrated = emitted.CommandsEmitted,
            WidgetsMapped = emitted.WidgetsMapped
        };
        result.GeneratedFiles.Add(appStPath);
        result.GeneratedFiles.Add(projectsStPath);
        result.Diagnostics.AddRange(project.Diagnostics);

        if (project.Pages.Any(p => p.IsFlyoutPage) || project.UsesFlyoutChrome)
            WriteFlyoutPlatformExtensions(fullOut, result);

        // Post-migration validation: parse generated .st files and smoke-evaluate init & view:dispatch:.
        ValidateGeneratedWorkspace(fullOut, emitted.EntryClassName, buildNativeTargets, result);

        result.ReportMarkdown = BuildMarkdownReport(project, result);
        File.WriteAllText(reportPath, result.ReportMarkdown);
        result.GeneratedFiles.Add(reportPath);

        return result;
    }

    private static void WriteFlyoutPlatformExtensions(string outputDir, MauiMigrationResult result)
    {
        var platforms = new (string Folder, string FileName, string Protocol, string Prefix)[]
        {
            ("iOS", "FlyoutChrome.ios.st", "native-ios", "ios-status:"),
            ("Android", "FlyoutChrome.android.st", "native-android", "android-status:"),
            ("macOS", "FlyoutChrome.macos.st", "native-macos", "macos-status:"),
            ("Windows", "FlyoutChrome.win.st", "native-windows", "windows-status:")
        };

        foreach (var (folder, fileName, protocol, prefix) in platforms)
        {
            var dir = Path.Combine(outputDir, "Platforms", folder);
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, fileName);
            var source =
                $"\"Platform extension for the migrated Flyout status bar. No MAUI handler.\"\n" +
                $"FlyoutChrome class >> applyStatusBarForRoute: route [\n" +
                $"    <protocol: '{protocol}'>\n" +
                $"    ^ '{prefix}' , route asString\n" +
                $"]\n";
            File.WriteAllText(path, source);
            result.GeneratedFiles.Add(path);
        }

        var interopPath = Path.Combine(outputDir, "smallsharp.interop.json");
        var interop = """
{
  "libraries": [],
  "mappings": [
    {
      "receiverType": "FlyoutChrome",
      "selector": "applyStatusBarForRoute:",
      "swiftTemplate": "ssConcat(\"ios-status:\", {0})",
      "kotlinTemplate": "ssConcat(\"android-status:\", {0})",
      "csharpTemplate": "SmallSharpRuntime.Concat(\"aot-status:\", {0})",
      "csharpDesktopTemplate": "SmallSharpRuntime.Concat(\"desktop-status:\", {0})"
    }
  ]
}
""";
        File.WriteAllText(interopPath, interop);
        result.GeneratedFiles.Add(interopPath);
    }

    private static void ValidateGeneratedWorkspace(
        string outputDir,
        string entryClassName,
        bool buildNativeTargets,
        MauiMigrationResult result)
    {
        try
        {
            var parser = new SmalltalkParser();
            foreach (var file in result.GeneratedFiles.Where(f => f.EndsWith(".st", StringComparison.OrdinalIgnoreCase)))
            {
                var (classes, methods) = parser.ParseFile(file);
                if (classes.Count == 0 && methods.Count == 0)
                    throw new InvalidOperationException($"Generated file '{Path.GetFileName(file)}' produced no classes or methods.");
            }

            var ws = new SmalltalkWorkspace(outputDir);
            var appInst = ws.Interpreter.Instantiate(entryClassName);
            var initVal = ws.Interpreter.SendMessage(appInst, "init");
            var (model, _) = StTransition.Unwrap(initVal);

            // Smoke-test view:dispatch: with a no-op Smalltalk block.
            var noopDispatch = ws.Interpreter.Evaluate("[ :m | m ]");
            var rootView = ws.Interpreter.SendMessage(appInst, "view:dispatch:", model, noopDispatch);
            if (rootView is not StWidgetNode)
                throw new InvalidOperationException($"{entryClassName}>>view:dispatch: did not return a widget tree.");

            if (buildNativeTargets)
            {
                ws.RebuildAllTargets();
            }

            result.ValidationSucceeded = true;
            result.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Info,
                outputDir,
                null,
                "Validation",
                $"Verified {entryClassName} parses cleanly and evaluates init + view:dispatch: ({SmalltalkInterpreter.FormatValue(rootView)})."));
        }
        catch (Exception ex)
        {
            result.ValidationSucceeded = false;
            result.ValidationError = ex.Message;
            result.Diagnostics.Add(new MauiMigrationDiagnostic(
                MauiDiagnosticSeverity.Gap,
                outputDir,
                null,
                "Validation",
                $"Post-migration validation failed: {ex.Message}"));
        }
    }

    private static string BuildMarkdownReport(MauiProjectInfo project, MauiMigrationResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# SmallSharp MAUI Migration Report — {result.ProjectName}");
        sb.AppendLine();
        sb.AppendLine($"- **Source MAUI directory:** `{result.InputDirectory}`");
        sb.AppendLine($"- **Generated SmallSharp workspace:** `{result.OutputDirectory}`");
        sb.AppendLine($"- **Entry MVU class:** `{result.EntryClassName}`");
        sb.AppendLine($"- **Project manifest:** `{result.ProjectManifestClassName}`");
        sb.AppendLine($"- **Validation:** {(result.ValidationSucceeded ? "Passed (SmalltalkParser + init + view:dispatch:)" : $"Failed — {result.ValidationError}")}");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine($"- Pages migrated: **{result.PagesMigrated}**");
        sb.AppendLine($"- State properties migrated: **{result.PropertiesMigrated}**");
        sb.AppendLine($"- Commands migrated: **{result.CommandsMigrated}**");
        sb.AppendLine($"- Widgets mapped: **{result.WidgetsMapped}**");
        sb.AppendLine($"- Diagnostics: **{result.GapCount}** gap(s), **{result.WarningCount}** warning(s), **{result.InfoCount}** info");
        sb.AppendLine();

        AppendDiagnosticSection(sb, "Migration Gaps (Manual Follow-up Required)", result.Diagnostics.Where(d => d.Severity == MauiDiagnosticSeverity.Gap).ToList());
        AppendDiagnosticSection(sb, "Warnings (Simplified / Best-Effort Mappings)", result.Diagnostics.Where(d => d.Severity == MauiDiagnosticSeverity.Warning).ToList());
        AppendDiagnosticSection(sb, "Info", result.Diagnostics.Where(d => d.Severity == MauiDiagnosticSeverity.Info).ToList());

        sb.AppendLine("## Next Steps");
        sb.AppendLine();
        sb.AppendLine($"1. Open `{result.OutputDirectory}` in `SmalltalkBrowser` or run `dotnet run --project src/St2Native.Cli -- \"{result.OutputDirectory}\"` to emit Swift, Kotlin, C#, and C# Desktop targets.");
        sb.AppendLine("2. Review any **Migration Gaps** above and refine `update:model:` or `view:dispatch:` in `Shared/*.st`.");
        sb.AppendLine("3. Wire native NuGet or platform services through `smallsharp.interop.json` if needed.");

        return sb.ToString();
    }

    private static void AppendDiagnosticSection(
        StringBuilder sb,
        string heading,
        List<MauiMigrationDiagnostic> items)
    {
        sb.AppendLine($"## {heading}");
        sb.AppendLine();
        if (items.Count == 0)
        {
            sb.AppendLine("_None._");
            sb.AppendLine();
            return;
        }

        foreach (var d in items)
        {
            var loc = d.Line is > 0 ? $"{d.SourceFile}:{d.Line}" : d.SourceFile;
            sb.Append($"- **[{d.Subject}]** (`{loc}`): {d.Message}");
            if (!string.IsNullOrWhiteSpace(d.Suggestion))
                sb.Append($" _Suggestion: {d.Suggestion}_");
            sb.AppendLine();
        }
        sb.AppendLine();
    }
}
