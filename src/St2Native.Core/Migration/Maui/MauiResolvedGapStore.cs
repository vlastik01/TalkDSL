using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Resolved-gap memory for remigrate <b>and</b> cross-project reuse.
/// <list type="bullet">
/// <item>Per-output <c>MigrationGaps/*.md</c> with <c>Status: Resolved</c></item>
/// <item>Bundled catalog embedded in St2Native.Core
/// (<c>Migration/Maui/BundledResolvedGaps/*.md</c>) — ships with the repo</item>
/// <item>User catalog <c>~/.talkdsl/maui-resolved-gaps/</c> (override with
/// <c>TALKDSL_MAUI_RESOLVED_GAPS</c>) so machine-local publish still wins</item>
/// </list>
/// When <c>TALKDSL_MAUI_RESOLVED_GAPS</c> is set, only that directory is loaded
/// (tests / CI isolation). Otherwise: bundled ∪ user home (user overrides bundled).
/// </summary>
public static class MauiResolvedGapStore
{
    public const string CatalogEnvVar = "TALKDSL_MAUI_RESOLVED_GAPS";

    /// <summary>Manifest resource name fragment for bundled gap markdown.</summary>
    public const string BundledResourceMarker = "BundledResolvedGaps";

    public sealed record ResolvedGap(
        string Subject,
        string SourceHint,
        string Markdown,
        string PreferredFileName);

    /// <summary>
    /// True when the gap markdown has a Status line starting with Resolved
    /// (e.g. <c>- **Status:** Resolved in Shared/…</c>).
    /// </summary>
    public static bool IsResolvedMarkdown(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return false;
        foreach (var rawLine in markdown.Split('\n'))
        {
            var line = rawLine.Trim().TrimStart('-').TrimStart();
            const string bold = "**Status:**";
            const string plain = "Status:";
            string value;
            if (line.StartsWith(bold, StringComparison.OrdinalIgnoreCase))
                value = line[bold.Length..].Trim().TrimStart('*').Trim();
            else if (line.StartsWith(plain, StringComparison.OrdinalIgnoreCase))
                value = line[plain.Length..].Trim();
            else
                continue;
            if (value.StartsWith("Resolved", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Global catalog directory shared across all MAUI → TalkDSL migrations.
    /// </summary>
    public static string GetCatalogDirectory()
    {
        var env = Environment.GetEnvironmentVariable(CatalogEnvVar);
        if (!string.IsNullOrWhiteSpace(env))
            return Path.GetFullPath(env.Trim());
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".talkdsl",
            "maui-resolved-gaps");
    }

    public static IReadOnlyList<ResolvedGap> LoadResolved(string outputDir)
        => LoadResolvedFromDirectory(Path.Combine(outputDir, "MigrationGaps"));

    /// <summary>
    /// Cross-project catalog: bundled repo resolutions plus (when env unset) user home.
    /// Setting <see cref="CatalogEnvVar"/> isolates to that directory only.
    /// </summary>
    public static IReadOnlyList<ResolvedGap> LoadCatalog()
    {
        var userOrIsolated = LoadResolvedFromDirectory(GetCatalogDirectory());
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(CatalogEnvVar)))
            return userOrIsolated;

        var bundled = LoadBundledCatalog();
        // User home wins over bundled for the same subject.
        return MergeLocalAndCatalog(userOrIsolated, bundled);
    }

    /// <summary>Load Status: Resolved markdown embedded in this assembly.</summary>
    public static IReadOnlyList<ResolvedGap> LoadBundledCatalog()
    {
        var asm = typeof(MauiResolvedGapStore).Assembly;
        var list = new List<ResolvedGap>();
        foreach (var name in asm.GetManifestResourceNames())
        {
            if (!name.Contains(BundledResourceMarker, StringComparison.Ordinal) ||
                !name.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                continue;
            string md;
            try
            {
                using var stream = asm.GetManifestResourceStream(name);
                if (stream is null) continue;
                using var reader = new StreamReader(stream);
                md = reader.ReadToEnd();
            }
            catch
            {
                continue;
            }
            if (!IsResolvedMarkdown(md)) continue;

            var fileName = name;
            var markerIdx = name.LastIndexOf(BundledResourceMarker, StringComparison.Ordinal);
            if (markerIdx >= 0)
            {
                fileName = name[(markerIdx + BundledResourceMarker.Length)..].TrimStart('.', '/');
                if (string.IsNullOrWhiteSpace(fileName))
                    fileName = Path.GetFileName(name);
            }

            var subject = ExtractSubject(md) ?? Path.GetFileNameWithoutExtension(fileName);
            var source = ExtractBullet(md, "Source") ?? "";
            list.Add(new ResolvedGap(subject, source, md, fileName));
        }
        return list;
    }

    /// <summary>
    /// Local project resolutions win over the catalog for the same subject.
    /// </summary>
    public static IReadOnlyList<ResolvedGap> MergeLocalAndCatalog(
        IReadOnlyList<ResolvedGap> local,
        IReadOnlyList<ResolvedGap> catalog)
    {
        var map = new Dictionary<string, ResolvedGap>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in catalog)
            map[r.Subject] = r;
        foreach (var r in local)
            map[r.Subject] = r;
        return map.Values.ToList();
    }

    /// <summary>
    /// Copy Status: Resolved gap markdown from a migrated output into the user catalog
    /// so later projects can reuse them.
    /// </summary>
    public static int PublishOutputToCatalog(string outputDir)
    {
        var local = LoadResolved(outputDir);
        if (local.Count == 0) return 0;
        return PublishToCatalog(local);
    }

    /// <summary>
    /// <c>- **Status:** Resolved (local) …</c> — app-specific fix (page keys, model keys) that must
    /// not be published to the cross-project catalog, where subject-only matching would reuse it.
    /// </summary>
    public static bool IsLocalOnlyResolution(string markdown)
        => Regex.IsMatch(markdown, @"^\s*-\s+\*\*Status:\*\*\s*Resolved\s*\(local\)",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);

    public static int PublishToCatalog(IEnumerable<ResolvedGap> gaps)
    {
        var dir = GetCatalogDirectory();
        Directory.CreateDirectory(dir);
        var n = 0;
        foreach (var r in gaps)
        {
            if (string.IsNullOrWhiteSpace(r.Markdown) || !IsResolvedMarkdown(r.Markdown) ||
                IsLocalOnlyResolution(r.Markdown))
                continue;
            var stem = SanitizeFileStem(r.Subject);
            var path = Path.Combine(dir, stem + ".md");
            File.WriteAllText(path, EnsureCatalogProvenance(r.Markdown, r.Subject));
            n++;
        }
        return n;
    }

    public static bool MatchesResolved(MauiMigrationDiagnostic d, IReadOnlyList<ResolvedGap> resolved)
    {
        if (resolved.Count == 0) return false;
        foreach (var r in resolved)
        {
            if (!string.Equals(r.Subject, d.Subject, StringComparison.OrdinalIgnoreCase))
                continue;
            // Subject match is enough across projects (AddNewLineCommand_2/_3 family).
            return true;
        }
        return false;
    }

    /// <summary>
    /// Demote Gap diagnostics covered by local or catalog resolutions.
    /// </summary>
    public static void DemoteResolvedDiagnostics(MauiMigrationResult result, IReadOnlyList<ResolvedGap> resolved)
    {
        if (resolved.Count == 0) return;
        for (var i = 0; i < result.Diagnostics.Count; i++)
        {
            var d = result.Diagnostics[i];
            if (d.Severity != MauiDiagnosticSeverity.Gap) continue;
            if (!MatchesResolved(d, resolved)) continue;
            result.Diagnostics[i] = d with
            {
                Severity = MauiDiagnosticSeverity.Info,
                Suggestion =
                    "Previously resolved (local MigrationGaps, bundled repo catalog, and/or ~/.talkdsl/maui-resolved-gaps).",
                GapSuggestion = null
            };
        }
    }

    /// <summary>
    /// Replace newly emitted <c>#msg -&gt; [ … ]</c> branches with the prior Shared
    /// implementation when that message comes from a resolved gap subject.
    /// </summary>
    public static string MergePreservedUpdateBranches(
        string previousShared,
        string newlyEmittedShared,
        IReadOnlyList<ResolvedGap> resolved)
    {
        if (string.IsNullOrWhiteSpace(previousShared) || resolved.Count == 0)
            return newlyEmittedShared;

        var result = newlyEmittedShared;
        var previousUpdates = UpdateMethodSpans(previousShared);
        foreach (var symbol in SymbolsFor(resolved))
        {
            if (previousUpdates.Count == 0)
            {
                if (TryExtractMatchBranch(previousShared, symbol, out var oldBranch) &&
                    !IsHollowTodoBranch(oldBranch) &&
                    TryExtractMatchBranch(result, symbol, out _))
                    result = ReplaceMatchBranch(result, symbol, oldBranch);
                continue;
            }

            // Pages often share message names (#next, #closePopup); merge per class update: method.
            foreach (var (cls, start, length) in previousUpdates)
            {
                var previousSegment = previousShared.Substring(start, length);
                if (!TryExtractMatchBranch(previousSegment, symbol, out var oldBranch) ||
                    IsHollowTodoBranch(oldBranch))
                    continue;
                var target = UpdateMethodSpans(result).FirstOrDefault(u => u.Class == cls);
                if (target.Class is null) continue;
                var segment = result.Substring(target.Start, target.Length);
                if (!TryExtractMatchBranch(segment, symbol, out _)) continue;
                result = result[..target.Start] + ReplaceMatchBranch(segment, symbol, oldBranch) +
                         result[(target.Start + target.Length)..];
            }
        }

        return result;
    }

    private static readonly Regex MethodHeaderRegex = new(
        @"^(?<cls>[A-Za-z_][A-Za-z0-9_]*) >> (?<sel>[^\[\r\n]+)\[", RegexOptions.Multiline | RegexOptions.Compiled);

    private static List<(string Class, int Start, int Length)> UpdateMethodSpans(string source)
    {
        var spans = new List<(string, int, int)>();
        var headers = MethodHeaderRegex.Matches(source);
        for (var i = 0; i < headers.Count; i++)
        {
            if (!headers[i].Groups["sel"].Value.TrimStart().StartsWith("update:", StringComparison.Ordinal))
                continue;
            var start = headers[i].Index;
            var end = i + 1 < headers.Count ? headers[i + 1].Index : source.Length;
            spans.Add((headers[i].Groups["cls"].Value, start, end - start));
        }
        return spans;
    }

    /// <summary>
    /// Apply Implemented/Suggested Smalltalk branches from resolved gap markdown
    /// (catalog or local) onto hollow TODO stubs in a freshly emitted Shared file.
    /// Used so a new project inherits solutions from other migrations.
    /// </summary>
    public static string ApplyCatalogImplementations(
        string newlyEmittedShared,
        IReadOnlyList<ResolvedGap> resolved)
    {
        if (resolved.Count == 0 || string.IsNullOrWhiteSpace(newlyEmittedShared))
            return newlyEmittedShared;

        var result = newlyEmittedShared;
        foreach (var r in resolved)
        {
            var st = ExtractImplementationSmalltalk(r.Markdown);
            if (string.IsNullOrWhiteSpace(st)) continue;

            foreach (var symbol in SymbolsFor(new[] { r }))
            {
                if (!TryExtractMatchBranch(st, symbol, out var catalogBranch))
                    continue;
                if (IsHollowTodoBranch(catalogBranch))
                    continue;
                // Replace every hollow occurrence. Shared pages reuse the same stub symbol.
                result = ReplaceHollowMatchBranches(result, symbol, catalogBranch, r);
            }
        }

        return result;
    }

    public static bool TryExtractMatchBranch(string source, string symbol, out string branchBodyWithBrackets)
    {
        branchBodyWithBrackets = "";
        var needle = "#" + symbol + " ->";
        var idx = 0;
        while (true)
        {
            idx = source.IndexOf(needle, idx, StringComparison.Ordinal);
            if (idx < 0) return false;
            var after = idx + needle.Length;
            if (idx + 1 + symbol.Length < source.Length)
            {
                var cAfterSym = source[idx + 1 + symbol.Length];
                if (char.IsLetterOrDigit(cAfterSym) || cAfterSym == '_')
                {
                    idx = after;
                    continue;
                }
            }
            break;
        }

        var bracket = source.IndexOf('[', idx);
        if (bracket < 0 || bracket > idx + needle.Length + 8) return false;

        var depth = 0;
        var inStr = false;
        var inComment = false;
        for (var i = bracket; i < source.Length; i++)
        {
            var c = source[i];

            // Smalltalk "..." comments — must skip so apostrophes inside TODO text
            // (e.g. Toast.Make('...')) do not toggle string mode and blow past ].
            if (inComment)
            {
                if (c == '"')
                {
                    if (i + 1 < source.Length && source[i + 1] == '"')
                    {
                        i++;
                        continue;
                    }
                    inComment = false;
                }
                continue;
            }

            if (inStr)
            {
                if (c == '\'')
                {
                    if (i + 1 < source.Length && source[i + 1] == '\'')
                    {
                        i++;
                        continue;
                    }
                    inStr = false;
                }
                continue;
            }

            if (c == '"')
            {
                inComment = true;
                continue;
            }

            if (c == '\'')
            {
                inStr = true;
                continue;
            }

            if (c == '[') depth++;
            else if (c == ']')
            {
                depth--;
                if (depth == 0)
                {
                    var end = i + 1;
                    if (end < source.Length && source[end] == '.')
                        end++;
                    branchBodyWithBrackets = source[idx..end];
                    return true;
                }
            }
        }
        return false;
    }

    public static string ReplaceMatchBranch(string source, string symbol, string newBranch)
    {
        if (!TryExtractMatchBranch(source, symbol, out var oldBranch))
            return source;
        var idx = source.IndexOf(oldBranch, StringComparison.Ordinal);
        if (idx < 0) return source;
        return source[..idx] + newBranch + source[(idx + oldBranch.Length)..];
    }

    /// <summary>Replace every hollow <c>#symbol -&gt; [ … ]</c> with the catalog branch.</summary>
    public static string ReplaceHollowMatchBranches(string source, string symbol, string catalogBranch)
        => ReplaceHollowMatchBranches(source, symbol, catalogBranch, catalogGap: null);

    public static string ReplaceHollowMatchBranches(
        string source,
        string symbol,
        string catalogBranch,
        ResolvedGap? catalogGap)
    {
        var result = source;
        var searchFrom = 0;
        var guard = 0;
        while (guard++ < 64 &&
               TryExtractMatchBranchFrom(result, symbol, searchFrom, out var existing, out var at))
        {
            if (!IsHollowTodoBranch(existing))
            {
                searchFrom = at + existing.Length;
                continue;
            }

            if (catalogGap is not null && !CatalogFillMatchesHollow(existing, catalogGap, symbol))
            {
                searchFrom = at + existing.Length;
                continue;
            }
            // Keep the stub's own dictionary separator (the catalog branch may have been last, without '.').
            var replacement = catalogBranch.TrimEnd().TrimEnd('.');
            if (existing.EndsWith('.'))
                replacement += ".";
            result = result[..at] + replacement + result[(at + existing.Length)..];
            searchFrom = at + replacement.Length;
        }
        return result;
    }

    private static bool TryExtractMatchBranchFrom(
        string source,
        string symbol,
        int start,
        out string branchBodyWithBrackets,
        out int at)
    {
        branchBodyWithBrackets = "";
        at = -1;
        if (start < 0 || start >= source.Length)
            return false;
        var slice = source[start..];
        if (!TryExtractMatchBranch(slice, symbol, out branchBodyWithBrackets))
            return false;
        at = start + slice.IndexOf(branchBodyWithBrackets, StringComparison.Ordinal);
        return at >= start;
    }

    /// <summary>Pull ```smalltalk fence under Implemented Smalltalk, else Suggested Smalltalk.</summary>
    public static string ExtractImplementationSmalltalk(string markdown)
    {
        var implemented = ExtractFenceAfterHeading(markdown, "Implemented Smalltalk");
        if (!string.IsNullOrWhiteSpace(implemented))
            return implemented;
        return ExtractFenceAfterHeading(markdown, "Suggested Smalltalk") ?? "";
    }

    private static IReadOnlyList<ResolvedGap> LoadResolvedFromDirectory(string dir)
    {
        if (!Directory.Exists(dir))
            return Array.Empty<ResolvedGap>();

        var list = new List<ResolvedGap>();
        foreach (var path in Directory.EnumerateFiles(dir, "*.md"))
        {
            string md;
            try { md = File.ReadAllText(path); }
            catch { continue; }
            if (!IsResolvedMarkdown(md)) continue;

            var subject = ExtractSubject(md) ?? Path.GetFileNameWithoutExtension(path);
            // Strip trailing _2/_3 from filename-derived subjects when title missing
            var source = ExtractBullet(md, "Source") ?? "";
            list.Add(new ResolvedGap(subject, source, md, Path.GetFileName(path)));
        }
        return list;
    }

    private static IEnumerable<string> SymbolsFor(IEnumerable<ResolvedGap> resolved)
    {
        var symbols = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in resolved)
        {
            var subject = r.Subject ?? "";
            if (subject.Length > 0)
            {
                symbols.Add(MauiNaming.CommandToMessageSymbol(subject));
                symbols.Add(MauiNaming.ToCamelCase(subject));
            }
            var leaf = Regex.Replace(subject, @"[^A-Za-z0-9_]", "");
            if (leaf.Length > 0)
            {
                // Hoisted Behaviors/Effects use behavior_*/effect_* stubs (see MauiInteractionHoister).
                symbols.Add(MauiNaming.ToCamelCase("behavior_" + leaf));
                symbols.Add(MauiNaming.ToCamelCase("effect_" + leaf));
            }
            symbols.Add("todoGap");

            // Also accept every `#symbol ->` in the Implemented Smalltalk fence so Masked
            // `#setSortXx` (etc.) apply without relying on subject→symbol heuristics alone.
            var fence = ExtractImplementationSmalltalk(r.Markdown);
            if (!string.IsNullOrWhiteSpace(fence))
            {
                foreach (Match m in Regex.Matches(fence, @"#([A-Za-z_][A-Za-z0-9_]*)\s*->"))
                    symbols.Add(m.Groups[1].Value);
            }
        }
        return symbols;
    }

    /// <summary>
    /// Catalog <c>#save</c> / <c>#refresh</c> must not fill an unrelated page command
    /// that happens to share the same message name.
    /// </summary>
    internal static bool CatalogFillMatchesHollow(string hollow, ResolvedGap gap, string symbol)
    {
        if (symbol.StartsWith("behavior_", StringComparison.Ordinal) ||
            symbol.StartsWith("effect_", StringComparison.Ordinal) ||
            symbol.Equals("todoGap", StringComparison.Ordinal))
            return true;

        var subject = gap.Subject ?? "";
        if (subject.StartsWith("NuGet:", StringComparison.OrdinalIgnoreCase))
            return true;
        if (subject.Contains("Behavior", StringComparison.OrdinalIgnoreCase) ||
            subject.Contains("Effect", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!hollow.Contains("TODO (MAUI", StringComparison.Ordinal))
            return true;

        foreach (var token in CatalogFillTokens(gap))
        {
            if (hollow.Contains(token, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static IEnumerable<string> CatalogFillTokens(ResolvedGap gap)
    {
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void AddFrom(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            foreach (Match m in Regex.Matches(text, @"[A-Za-z][A-Za-z0-9_]{5,}"))
                tokens.Add(m.Value);
        }

        AddFrom(gap.Subject);
        var md = gap.Markdown ?? "";
        var source = Regex.Match(md, @"\*\*Source:\*\*\s*(.+)");
        if (source.Success) AddFrom(source.Groups[1].Value);
        var message = Regex.Match(md, @"\*\*Message:\*\*\s*(.+)");
        if (message.Success) AddFrom(message.Groups[1].Value);
        return tokens;
    }

    /// <summary>
    /// True when a match branch is a hollow TODO stub (catalog may replace it).
    /// </summary>
    public static bool IsHollowTodoBranch(string branch)
    {
        // Emit stubs keep the original C# as "TODO (MAUI…)" comments next to a
        // putImmutable: '…fired' / 'Triggered (line N)' placeholder — treat those as hollow
        // even though they contain putImmutable: (otherwise catalog never applies).
        if (branch.Contains("TODO (MAUI", StringComparison.Ordinal) ||
            branch.Contains("TODO:", StringComparison.OrdinalIgnoreCase))
            return true;

        var trimmed = Regex.Replace(branch, "\"[^\"]*\"", " ");
        var meaningful = Regex.Replace(trimmed, @"#\w+\s*->\s*\[|\]\.?|\|\s*\w+(\s+\w+)*\s*\||\s+", " ");
        if (meaningful.Contains("addImmutable:", StringComparison.Ordinal) ||
            meaningful.Contains("withCmd:", StringComparison.Ordinal) ||
            meaningful.Contains("removeAtImmutable:", StringComparison.Ordinal))
            return false;
        if (Regex.IsMatch(meaningful, @"putImmutable:\s*'[^']*fired", RegexOptions.IgnoreCase))
            return true;
        if (Regex.IsMatch(meaningful, @"putImmutable:\s*'Triggered \(line", RegexOptions.IgnoreCase))
            return true;
        return !meaningful.Contains("putImmutable:", StringComparison.Ordinal) &&
               !meaningful.Contains("addImmutable:", StringComparison.Ordinal);
    }

    private static string? ExtractFenceAfterHeading(string md, string headingContains)
    {
        var headingIdx = md.IndexOf(headingContains, StringComparison.OrdinalIgnoreCase);
        if (headingIdx < 0) return null;
        var fence = md.IndexOf("```", headingIdx, StringComparison.Ordinal);
        if (fence < 0) return null;
        var start = md.IndexOf('\n', fence);
        if (start < 0) return null;
        start++;
        var end = md.IndexOf("```", start, StringComparison.Ordinal);
        if (end < 0) return null;
        return md[start..end].Trim();
    }

    private static string EnsureCatalogProvenance(string markdown, string subject)
    {
        if (markdown.Contains("Catalog:", StringComparison.OrdinalIgnoreCase))
            return markdown;
        // Keep Status: Resolved; note global reuse.
        if (markdown.Contains("**Status:**", StringComparison.OrdinalIgnoreCase))
            return markdown;
        return markdown.TrimEnd() + "\n\n- **Status:** Resolved (published to TalkDSL maui-resolved-gaps catalog).\n";
    }

    private static string SanitizeFileStem(string subject)
    {
        var s = Regex.Replace(subject ?? "Gap", @"[^\w]+", "_").Trim('_');
        if (string.IsNullOrWhiteSpace(s)) s = "Gap";
        if (s.Length > 80) s = s[..80];
        return s;
    }

    private static string? ExtractSubject(string md)
    {
        var m = Regex.Match(md, @"^#\s+Migration gap\s+[—\-]\s*(.+)\s*$", RegexOptions.Multiline);
        return m.Success ? m.Groups[1].Value.Trim() : null;
    }

    private static string? ExtractBullet(string md, string label)
    {
        var m = Regex.Match(md, $@"^\s*-\s+\*\*{Regex.Escape(label)}:\*\*\s*(.+)\s*$",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value.Trim().Trim('`') : null;
    }
}
