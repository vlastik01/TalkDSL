using System.Text;
using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Deterministic templates that turn migration gaps into copy-pasteable SmallSharp stubs.
/// </summary>
public static class MauiGapSuggestionBuilder
{
    public static void EnrichProjectGaps(MauiProjectInfo project)
    {
        for (var i = 0; i < project.Diagnostics.Count; i++)
        {
            var d = project.Diagnostics[i];
            if (d.Severity != MauiDiagnosticSeverity.Gap || d.GapSuggestion is not null)
                continue;

            var stub = project.HoistedInteractions.FirstOrDefault(h =>
                h.IsStubGap &&
                string.Equals(h.SourceType, d.Subject, StringComparison.OrdinalIgnoreCase) &&
                (h.Line == 0 || d.Line is null || h.Line == d.Line));

            var suggestion = stub is not null
                ? FromStubInteraction(stub)
                : FromDiagnostic(d);

            project.Diagnostics[i] = d with { GapSuggestion = suggestion };
            if (stub is not null)
                stub.GapSuggestion = suggestion;
        }

        foreach (var stub in project.HoistedInteractions.Where(h => h.IsStubGap && h.GapSuggestion is null))
            stub.GapSuggestion = FromStubInteraction(stub);
    }

    public static void EnrichResultGaps(MauiMigrationResult result, MauiProjectInfo? project = null)
    {
        if (project is not null)
            EnrichProjectGaps(project);

        for (var i = 0; i < result.Diagnostics.Count; i++)
        {
            var d = result.Diagnostics[i];
            if (d.Severity != MauiDiagnosticSeverity.Gap || d.GapSuggestion is not null)
                continue;
            result.Diagnostics[i] = d with { GapSuggestion = FromDiagnostic(d) };
        }
    }

    public static IReadOnlyList<string> WriteGapFiles(
        string outputDir,
        MauiMigrationResult result,
        IReadOnlyList<MauiResolvedGapStore.ResolvedGap>? preservedResolved = null)
    {
        preservedResolved ??= MauiResolvedGapStore.MergeLocalAndCatalog(
            MauiResolvedGapStore.LoadResolved(outputDir),
            MauiResolvedGapStore.LoadCatalog());
        MauiResolvedGapStore.DemoteResolvedDiagnostics(result, preservedResolved);

        var gaps = result.Diagnostics
            .Where(d => d.Severity == MauiDiagnosticSeverity.Gap && d.GapSuggestion is not null)
            .ToList();

        var dir = Path.Combine(outputDir, "MigrationGaps");
        // Only materialize resolved docs that belong to this project (local remigrate or
        // catalog hits that matched a diagnostic subject) — not the entire user catalog.
        var localSubjects = new HashSet<string>(
            MauiResolvedGapStore.LoadResolved(outputDir).Select(r => r.Subject),
            StringComparer.OrdinalIgnoreCase);
        var diagnosticSubjects = new HashSet<string>(
            result.Diagnostics.Select(d => d.Subject),
            StringComparer.OrdinalIgnoreCase);
        var toWriteResolved = preservedResolved
            .Where(r => localSubjects.Contains(r.Subject) || diagnosticSubjects.Contains(r.Subject))
            .GroupBy(x => x.Subject, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        var preservedSubjects = new HashSet<string>(
            toWriteResolved.Select(r => r.Subject),
            StringComparer.OrdinalIgnoreCase);

        if (Directory.Exists(dir))
        {
            foreach (var old in Directory.EnumerateFiles(dir, "*.md"))
                File.Delete(old);
        }
        else
            Directory.CreateDirectory(dir);
        result.MigrationGapsDirectory = dir;

        var written = new List<string>();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var r in toWriteResolved)
        {
            var preferredStem = Path.GetFileNameWithoutExtension(r.PreferredFileName ?? "");
            string fileName;
            if (!string.IsNullOrWhiteSpace(preferredStem) && usedNames.Add(preferredStem))
                fileName = preferredStem + ".md";
            else
                fileName = UniqueFileName(SanitizeFileName(r.Subject), usedNames) + ".md";
            var path = Path.Combine(dir, fileName);
            File.WriteAllText(path, r.Markdown);
            written.Add(path);
            result.GapSuggestionFiles.Add(path);
            result.GeneratedFiles.Add(path);
        }

        foreach (var d in gaps)
        {
            if (preservedSubjects.Contains(d.Subject))
                continue; // resolved via local or catalog — do not emit a fresh open TODO stub

            var fileName = UniqueFileName(SanitizeFileName(d.Subject), usedNames) + ".md";
            var path = Path.Combine(dir, fileName);
            File.WriteAllText(path, FormatGapMarkdown(d));
            written.Add(path);
            result.GapSuggestionFiles.Add(path);
            result.GeneratedFiles.Add(path);
        }

        return written;
    }

    public static string FormatGapMarkdown(MauiMigrationDiagnostic d)
    {
        var s = d.GapSuggestion ?? FromDiagnostic(d);
        var loc = d.Line is > 0 ? $"{d.SourceFile}:{d.Line}" : d.SourceFile;
        var sb = new StringBuilder();
        sb.AppendLine($"# Migration gap — {d.Subject}");
        sb.AppendLine();
        sb.AppendLine($"- **Category:** `{s.Category}`");
        sb.AppendLine($"- **Source:** `{loc}`");
        sb.AppendLine($"- **Message:** {d.Message}");
        if (!string.IsNullOrWhiteSpace(d.Suggestion))
            sb.AppendLine($"- **Summary:** {d.Suggestion}");
        sb.AppendLine();
        sb.AppendLine("## Suggested Smalltalk");
        sb.AppendLine();
        sb.AppendLine("```smalltalk");
        sb.AppendLine(s.SuggestedSmalltalk.TrimEnd());
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("## Host / emitter notes");
        sb.AppendLine();
        sb.AppendLine(s.SuggestedHostNotes.TrimEnd());
        sb.AppendLine();
        if (!string.IsNullOrWhiteSpace(s.SuggestedInterop))
        {
            sb.AppendLine("## Interop / Platforms sketch");
            sb.AppendLine();
            sb.AppendLine("```");
            sb.AppendLine(s.SuggestedInterop.TrimEnd());
            sb.AppendLine("```");
            sb.AppendLine();
        }
        if (!string.IsNullOrWhiteSpace(s.AgentPrompt))
        {
            sb.AppendLine("## Agent prompt (paste into Cursor)");
            sb.AppendLine();
            sb.AppendLine(s.AgentPrompt.TrimEnd());
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static MauiGapSuggestion FromStubInteraction(MauiHoistedInteraction stub)
    {
        var msg = stub.MessageSymbol ?? "effect_custom";
        var control = stub.ControlElement ?? "View";
        var isEffect = stub.Kind.Equals("Effect", StringComparison.OrdinalIgnoreCase);
        var category = isEffect ? MauiGapCategory.Effect : MauiGapCategory.Behavior;

        var st = isEffect
            ? EffectStubSmalltalk(msg, control, stub.SourceType)
            : BehaviorStubSmalltalk(msg, control, stub.SourceType);

        var host = isEffect
            ? $"Either bake a declarative widget prop (like focusBorderColor:) on <{control}>, or port platform drawing from the MAUI PlatformEffect into Platforms/*.android.st / *.ios.st / LiveDesktop BuildControl."
            : $"Wire a widget event on <{control}> (onTap:/onChange:/onSubmit:) that dispatches #{msg}. Ensure LiveDesktop and emitters invoke the block.";

        var interop = isEffect
            ? $"// Platforms/Android/{stub.SourceType}.android.st — optional native hook\n\"TODO: port {stub.SourceType} platform drawing\""
            : null;

        return new MauiGapSuggestion(
            category,
            st,
            host,
            interop,
            AgentPromptFor(category, stub.SourceType, control, msg, stub.SourceFile, stub.Line));
    }

    public static MauiGapSuggestion FromDiagnostic(MauiMigrationDiagnostic d)
    {
        var subject = d.Subject ?? "Gap";
        if (subject.StartsWith("NuGet:", StringComparison.OrdinalIgnoreCase))
            return NuGetSuggestion(subject["NuGet:".Length..].Trim(), d);
        if (subject.Equals("PlatformFiles", StringComparison.OrdinalIgnoreCase) ||
            d.Message.Contains("platform-specific", StringComparison.OrdinalIgnoreCase))
            return PlatformSuggestion(d);
        if (d.Message.Contains("Handler", StringComparison.OrdinalIgnoreCase) ||
            d.Message.Contains("unknown control", StringComparison.OrdinalIgnoreCase) ||
            d.Message.Contains("unmapped widget", StringComparison.OrdinalIgnoreCase))
            return HandlerOrControlSuggestion(subject, d);

        // Heuristic from subject / message for effect/behavior leftovers.
        if (subject.Contains("Effect", StringComparison.OrdinalIgnoreCase) ||
            d.Message.Contains("Effect", StringComparison.OrdinalIgnoreCase))
        {
            var msg = MauiNaming.ToCamelCase("effect_" + SanitizeTypeName(subject));
            return new MauiGapSuggestion(
                MauiGapCategory.Effect,
                EffectStubSmalltalk(msg, "View", subject),
                "Bake chrome into widget props when possible; otherwise port PlatformEffect code to Platforms/*.st.",
                $"// Platforms/Android/{SanitizeTypeName(subject)}.android.st\n\"TODO: port {subject}\"",
                AgentPromptFor(MauiGapCategory.Effect, subject, "View", msg, d.SourceFile, d.Line ?? 0));
        }

        if (subject.Contains("Behavior", StringComparison.OrdinalIgnoreCase) ||
            d.Message.Contains("Behavior", StringComparison.OrdinalIgnoreCase))
        {
            var msg = MauiNaming.ToCamelCase("behavior_" + SanitizeTypeName(subject));
            return new MauiGapSuggestion(
                MauiGapCategory.Behavior,
                BehaviorStubSmalltalk(msg, "View", subject),
                "Map the behavior event to onTap:/onChange:/onSubmit: and handle #{msg} in update:model:.",
                null,
                AgentPromptFor(MauiGapCategory.Behavior, subject, "View", msg, d.SourceFile, d.Line ?? 0));
        }

        return new MauiGapSuggestion(
            MauiGapCategory.Other,
            $"\"TODO migration gap: {subject}\"\n\"{d.Message}\"\n^ model",
            d.Suggestion ?? "Review the MAUI source and lower into MVU props, messages, or Platforms/*.st / smallsharp.interop.json.",
            null,
            AgentPromptFor(MauiGapCategory.Other, subject, "View", "todoGap", d.SourceFile, d.Line ?? 0));
    }

    private static MauiGapSuggestion NuGetSuggestion(string package, MauiMigrationDiagnostic d)
    {
        var safe = MauiNaming.ToCamelCase(SanitizeTypeName(package).Replace('.', '_'));
        var st =
            $"\"External package {package} — call via Cmd/Task after interop wiring.\"\n" +
            $"#call{MauiNaming.ToPascalCase(safe)} -> [\n" +
            $"    \"TODO: dispatch after native/interop returns\"\n" +
            $"    model at: #status putImmutable: '{package} not wired yet.'\n" +
            $"].";

        var interop =
            "{\n" +
            "  \"nativeLibraries\": [\n" +
            "    {\n" +
            $"      \"id\": \"{package}\",\n" +
            "      \"note\": \"Expose only the APIs this app needs via CSharpNativeAotLib or Platforms/*.st\"\n" +
            "    }\n" +
            "  ]\n" +
            "}";

        return new MauiGapSuggestion(
            MauiGapCategory.NuGet,
            st,
            $"Package '{package}' is not migrated. Port needed APIs into smallsharp.interop.json / CSharpNativeAotLib, then call them from update: via Cmd/Task.",
            interop,
            AgentPromptFor(MauiGapCategory.NuGet, package, "App", $"call{MauiNaming.ToPascalCase(safe)}", d.SourceFile, d.Line ?? 0));
    }

    private static MauiGapSuggestion PlatformSuggestion(MauiMigrationDiagnostic d)
    {
        var st =
            "\"Platform-specific MAUI code was detected under Platforms/.\"\n" +
            "\"Port each custom file into matching SmallSharp platform extensions:\"\n" +
            "\"  Platforms/iOS/*.ios.st\"\n" +
            "\"  Platforms/Android/*.android.st\"\n" +
            "\"  Platforms/macOS/*.macos.st\"\n" +
            "\"  Platforms/Windows/*.win.st\"";

        var interop =
            "\"Example Platforms/Android/CustomFeature.android.st\"\n" +
            "Object subclass: #CustomFeature\n" +
            "    instanceVariableNames: ''\n" +
            "    classVariableNames: ''.\n" +
            "\n" +
            "CustomFeature class >> run [\n" +
            "    <protocol: 'native-android'>\n" +
            "    \"TODO: call Android API / return value for Cmd\"\n" +
            "    ^ nil\n" +
            "]";

        return new MauiGapSuggestion(
            MauiGapCategory.Platform,
            st,
            "SmallSharp does not run MAUI Platform*.cs. Re-implement needed native hooks as .ios.st / .android.st / .macos.st / .win.st or interop.",
            interop,
            AgentPromptFor(MauiGapCategory.Platform, "PlatformFiles", "App", "platformPort", d.SourceFile, d.Line ?? 0));
    }

    private static MauiGapSuggestion HandlerOrControlSuggestion(string subject, MauiMigrationDiagnostic d)
    {
        var kind = MauiNaming.ToPascalCase(SanitizeTypeName(subject));
        if (string.IsNullOrWhiteSpace(kind)) kind = "CustomControl";
        var st =
            $"\"Unmapped MAUI control/handler '{subject}' → declare a widget kind and host case.\"\n" +
            $"add: ({kind} new\n" +
            $"    \"TODO: map MAUI bindable properties to SmallSharp cascades\"\n" +
            $"    yourself);";

        var host =
            $"Add a \"{kind}\" branch in LiveDesktop BuildControl and in KotlinAndroid/Swift/CSharpDesktop emitters. " +
            "Map props from the MAUI Handler / control; wire events to onTap:/onChange: blocks.";

        return new MauiGapSuggestion(
            MauiGapCategory.HandlerOrControl,
            st,
            host,
            null,
            AgentPromptFor(MauiGapCategory.HandlerOrControl, subject, kind, "customControl", d.SourceFile, d.Line ?? 0));
    }

    private static string EffectStubSmalltalk(string msg, string control, string sourceType) =>
        $"\"Stub for MAUI Effect {sourceType} on <{control}>.\"\n" +
        $"\"1) Prefer baking chrome: focusBorderColor: / borderColor: / opacity: etc.\"\n" +
        $"\"2) Or handle a message after a platform hook:\"\n" +
        $"#{msg} -> [\n" +
        $"    model at: #status putImmutable: 'TODO: implement {sourceType}'.\n" +
        $"].";

    private static string BehaviorStubSmalltalk(string msg, string control, string sourceType) =>
        $"\"Stub for MAUI Behavior {sourceType} on <{control}>.\"\n" +
        $"\"In view:dispatch: wire the control event, e.g.:\"\n" +
        $"\"  onTap: [ dispatch value: #{msg} ];\"\n" +
        $"#{msg} -> [\n" +
        $"    model at: #status putImmutable: 'TODO: implement {sourceType}'.\n" +
        $"].";

    private static string AgentPromptFor(
        MauiGapCategory category,
        string sourceType,
        string control,
        string msg,
        string sourceFile,
        int line)
    {
        var loc = line > 0 ? $"{sourceFile}:{line}" : sourceFile;
        return
            $"SmallSharp MAUI migration gap ({category}).\n" +
            $"Source: {loc}\n" +
            $"MAUI type: {sourceType} on <{control}>\n" +
            $"Suggested message: #{msg}\n" +
            "Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, " +
            "and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.";
    }

    private static string SanitizeTypeName(string typeName)
    {
        var leaf = typeName;
        var dot = leaf.LastIndexOf('.');
        if (dot >= 0) leaf = leaf[(dot + 1)..];
        var colon = leaf.LastIndexOf(':');
        if (colon >= 0) leaf = leaf[(colon + 1)..];
        return Regex.Replace(leaf, @"[^\w]+", "");
    }

    private static string SanitizeFileName(string subject)
    {
        var s = Regex.Replace(subject ?? "Gap", @"[^\w]+", "_").Trim('_');
        if (string.IsNullOrWhiteSpace(s)) s = "Gap";
        if (s.Length > 80) s = s[..80];
        return s;
    }

    private static string UniqueFileName(string baseName, HashSet<string> used)
    {
        var name = baseName;
        var i = 2;
        while (!used.Add(name))
        {
            name = $"{baseName}_{i}";
            i++;
        }
        return name;
    }
}
