using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Ast;
using St2Native.Core.Migration.Maui;

namespace St2Native.Core.Workspace;

/// <summary>
/// Resolves a <c>&lt;primitive: #name&gt;</c> tag to the host source that actually runs it.
/// Hosts usually match the Smalltalk selector (<c>add:</c>), not the primitive symbol.
/// </summary>
public static class PrimitiveImplementationBrowser
{
    private static readonly Regex PrimitiveTagRegex = new(
        @"<primitive:\s*#([A-Za-z_][A-Za-z0-9_]*)>",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly HashSet<string> CatalogPrimitiveNames = CollectCatalogPrimitiveNames();

    private static readonly string[] ImplementationRelativePaths =
    [
        Path.Combine("src", "St2Native.Core", "Interpreter", "SmalltalkInterpreter.cs"),
        Path.Combine("src", "St2Native.Core", "Interpreter", "SmalltalkAsync.cs"),
        Path.Combine("src", "St2Native.Core", "Emitters", "CSharpTranspiler.cs"),
        Path.Combine("src", "St2Native.Core", "Emitters", "CSharpEmitter.cs"),
        Path.Combine("src", "St2Native.Core", "Emitters", "CSharpDesktopEmitter.cs"),
        Path.Combine("src", "St2Native.Core", "Emitters", "KotlinEmitter.cs"),
        Path.Combine("src", "St2Native.Core", "Emitters", "SwiftEmitter.cs"),
        Path.Combine("src", "St2Native.Core", "Emitters", "AppIrPrimitiveLoweringEmitter.cs"),
        Path.Combine("src", "St2Native.Core", "Primitives", "CanonicalPrimitiveCatalog.cs"),
    ];

    public static bool IsKnownPrimitive(string? name)
        => !string.IsNullOrWhiteSpace(name) && CatalogPrimitiveNames.Contains(name);

    /// <summary>
    /// Resolve a primitive name from a selection or the token under the caret.
    /// Accepts <c>#widgetAddChild</c>, <c>widgetAddChild</c>, or a caret inside
    /// <c>&lt;primitive: #widgetAddChild&gt;</c>.
    /// </summary>
    public static string? ResolvePrimitiveName(string text, string? selectedText, int caretOffset)
    {
        var fromSelection = NormalizePrimitiveName(selectedText);
        if (fromSelection is not null && (IsKnownPrimitive(fromSelection) || TagContains(text, fromSelection)))
            return fromSelection;

        var fromTag = PrimitiveTagAt(text, caretOffset);
        if (fromTag is not null)
            return fromTag;

        var token = SelectorBrowser.ExtractTokenAt(text, caretOffset);
        var fromToken = NormalizePrimitiveName(token);
        if (fromToken is null)
            return null;

        if (IsKnownPrimitive(fromToken) || TagContains(text, fromToken))
            return fromToken;

        return null;
    }

    public static IReadOnlyList<string> CatalogMethodsUsing(string primitiveName)
    {
        var name = NormalizePrimitiveName(primitiveName);
        if (name is null)
            return Array.Empty<string>();

        var marker = $"<primitive: #{name}>";
        var results = new List<string>();
        foreach (var spec in BuiltInClassCatalog.All)
        {
            foreach (var method in spec.Methods)
            {
                if ((method.BodySource ?? string.Empty).Contains(marker, StringComparison.Ordinal))
                {
                    var side = method.IsClassSide ? " class" : "";
                    results.Add($"{method.ClassName}{side}>>{method.Selector}");
                }
            }
        }

        return results;
    }

    public static PrimitiveImplementationReport Find(string? repoRoot, string primitiveName)
    {
        var name = NormalizePrimitiveName(primitiveName) ?? primitiveName.Trim();
        var catalogMethods = CatalogMethodsUsing(name);
        if (string.IsNullOrWhiteSpace(repoRoot) || !Directory.Exists(repoRoot))
        {
            return new PrimitiveImplementationReport(
                name,
                catalogMethods,
                Array.Empty<PrimitiveImplementationSite>(),
                repoRoot,
                SourceRootFound: false);
        }

        var needles = BuildNeedles(name);
        var sites = new List<PrimitiveImplementationSite>();
        var seen = new HashSet<(string Path, int Line)>();

        foreach (var relative in ImplementationRelativePaths)
        {
            var full = Path.Combine(repoRoot, relative);
            if (!File.Exists(full))
                continue;

            var text = File.ReadAllText(full);
            var lines = SplitLines(text);
            foreach (var needle in needles)
            {
                for (var i = 0; i < lines.Length; i++)
                {
                    if (lines[i].IndexOf(needle, StringComparison.Ordinal) < 0)
                        continue;
                    if (!seen.Add((relative, i + 1)))
                        continue;

                    var snippet = ExtractSnippet(lines, i);
                    sites.Add(new PrimitiveImplementationSite(
                        Host: HostLabel(relative),
                        RelativePath: relative.Replace('\\', '/'),
                        AbsolutePath: full,
                        Line: i + 1,
                        Needle: needle,
                        Snippet: snippet));
                }
            }
        }

        return new PrimitiveImplementationReport(
            name,
            catalogMethods,
            sites
                .OrderBy(s => HostOrder(s.Host))
                .ThenBy(s => s.RelativePath, StringComparer.Ordinal)
                .ThenBy(s => s.Line)
                .ToList(),
            repoRoot,
            SourceRootFound: true);
    }

    public static string? TryFindRepoRoot(params string?[] starts)
    {
        foreach (var start in starts)
        {
            if (string.IsNullOrWhiteSpace(start))
                continue;
            var found = HostParityReport.TryFindRepoRoot(start);
            if (found is not null)
                return found;
        }

        return HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Environment.CurrentDirectory);
    }

    public static string FormatReport(PrimitiveImplementationReport report)
    {
        var sb = new StringBuilder();
        sb.Append("# primitive: #").Append(report.PrimitiveName).AppendLine();
        sb.AppendLine();
        sb.AppendLine("Catalog methods that declare this primitive:");
        if (report.CatalogMethods.Count == 0)
            sb.AppendLine("  (none in BuiltInClassCatalog)");
        else
        {
            foreach (var method in report.CatalogMethods)
                sb.Append("  ").AppendLine(method);
        }

        sb.AppendLine();
        if (!report.SourceRootFound)
        {
            sb.AppendLine("Host source files were not found next to this TalkDSL Studio build.");
            sb.AppendLine("Open the TalkDSL repository and search for the selector, not the primitive symbol.");
            return sb.ToString();
        }

        if (report.Sites.Count == 0)
        {
            sb.AppendLine("No host implementation lines matched.");
            sb.AppendLine("Hosts usually match the Smalltalk selector, not the primitive name.");
            return sb.ToString();
        }

        foreach (var site in report.Sites)
        {
            sb.Append("// ").Append(site.Host)
                .Append(" — ").Append(site.RelativePath)
                .Append(':').Append(site.Line)
                .AppendLine();
            sb.AppendLine(site.Snippet.TrimEnd());
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static string? NormalizePrimitiveName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var s = raw.Trim();
        var tag = PrimitiveTagRegex.Match(s);
        if (tag.Success)
            return tag.Groups[1].Value;

        if (s.StartsWith('#'))
            s = s[1..].Trim();

        if (s.Length == 0 || !s.All(c => char.IsLetterOrDigit(c) || c == '_'))
            return null;

        return s;
    }

    private static string? PrimitiveTagAt(string text, int caretOffset)
    {
        if (string.IsNullOrEmpty(text))
            return null;

        var caret = Math.Clamp(caretOffset, 0, text.Length);
        foreach (Match match in PrimitiveTagRegex.Matches(text))
        {
            if (caret >= match.Index && caret <= match.Index + match.Length)
                return match.Groups[1].Value;
        }

        return null;
    }

    private static bool TagContains(string text, string primitiveName)
        => !string.IsNullOrEmpty(text)
           && text.Contains($"<primitive: #{primitiveName}>", StringComparison.Ordinal);

    private static HashSet<string> CollectCatalogPrimitiveNames()
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var spec in BuiltInClassCatalog.All)
        {
            foreach (var method in spec.Methods)
            {
                foreach (Match match in PrimitiveTagRegex.Matches(method.BodySource ?? string.Empty))
                    set.Add(match.Groups[1].Value);
            }
        }

        return set;
    }

    private static IReadOnlyList<string> BuildNeedles(string primitiveName)
    {
        var needles = new List<string> { primitiveName };

        switch (primitiveName)
        {
            case "widgetAddChild":
                needles.Add("ssWidgetAdd");
                needles.Add("WidgetAdd(");
                needles.Add("selector == \"add:\"");
                needles.Add("widget.Children.Add(child)");
                break;
            case "widgetSetChild":
                needles.Add("ssWidgetSetChild");
                needles.Add("WidgetSetChild(");
                needles.Add("selector == \"flyout:\"");
                needles.Add("selector == \"detail:\"");
                break;
            case "widgetProp":
                needles.Add("ssWidgetProp");
                needles.Add("WidgetProp(");
                needles.Add("widget.Props[selector.TrimEnd(':')]");
                break;
            case "widgetFlag":
                needles.Add("ssWidgetFlag");
                needles.Add("WidgetFlag(");
                needles.Add("BuiltInClassCatalog.IsWidgetFlag(selector)");
                break;
            case "widgetOnTap":
                needles.Add("selector == \"onTap:\"");
                needles.Add("widget.OnTap");
                break;
            case "widgetNew":
                needles.Add("SmalltalkParser.IsUiWidgetClass(name)");
                needles.Add("new StWidgetNode");
                needles.Add("selector == \"new\"");
                break;
            case "instantiate":
                needles.Add("return Instantiate(cref.ClassName)");
                needles.Add("selector == \"new\"");
                break;
            default:
                foreach (var method in CatalogMethodNodesUsing(primitiveName))
                {
                    if (IsTooBroadSelector(method.Selector))
                        continue;
                    needles.Add($"\"{method.Selector}\"");
                    if (method.IsClassSide)
                        needles.Add($"name == \"{method.ClassName}\"");
                }
                break;
        }

        return needles.Distinct(StringComparer.Ordinal).ToList();
    }

    private static IEnumerable<MethodNode> CatalogMethodNodesUsing(string primitiveName)
    {
        var marker = $"<primitive: #{primitiveName}>";
        foreach (var spec in BuiltInClassCatalog.All)
        {
            foreach (var method in spec.Methods)
            {
                if ((method.BodySource ?? string.Empty).Contains(marker, StringComparison.Ordinal))
                    yield return method;
            }
        }
    }

    private static bool IsTooBroadSelector(string selector)
        => selector is "new" or "asString" or "yourself" or "value" or "name";

    private static string HostLabel(string relativePath)
    {
        var file = Path.GetFileName(relativePath);
        if (file is "SmalltalkInterpreter.cs" or "SmalltalkAsync.cs")
            return "Live";
        if (file.StartsWith("CSharp", StringComparison.Ordinal))
            return "C#";
        if (file.StartsWith("Kotlin", StringComparison.Ordinal))
            return "Kotlin";
        if (file.StartsWith("Swift", StringComparison.Ordinal))
            return "Swift";
        if (file.Contains("AppIr", StringComparison.Ordinal) || file.Contains("CanonicalPrimitive", StringComparison.Ordinal))
            return "AppIr";
        return "Host";
    }

    private static int HostOrder(string host) => host switch
    {
        "Live" => 0,
        "C#" => 1,
        "Kotlin" => 2,
        "Swift" => 3,
        "AppIr" => 4,
        _ => 5
    };

    private static string[] SplitLines(string text)
        => text.Replace("\r\n", "\n").Split('\n');

    private static string ExtractSnippet(string[] lines, int matchIndex)
    {
        var start = FindSnippetStart(lines, matchIndex);
        var end = FindSnippetEnd(lines, start, matchIndex);
        var sb = new StringBuilder();
        for (var i = start; i <= end; i++)
        {
            sb.Append((i + 1).ToString().PadLeft(5));
            sb.Append("  ");
            sb.AppendLine(lines[i]);
        }

        return sb.ToString();
    }

    private static int FindSnippetStart(string[] lines, int matchIndex)
    {
        for (var i = matchIndex; i >= 0 && matchIndex - i <= 12; i--)
        {
            var trim = lines[i].TrimStart();
            if (trim.StartsWith("fun ", StringComparison.Ordinal)
                || trim.StartsWith("public func ", StringComparison.Ordinal)
                || trim.StartsWith("func ", StringComparison.Ordinal)
                || trim.StartsWith("public static ", StringComparison.Ordinal)
                || trim.StartsWith("private static ", StringComparison.Ordinal)
                || trim.StartsWith("private object?", StringComparison.Ordinal)
                || trim.StartsWith("if (", StringComparison.Ordinal)
                || trim.StartsWith("case ", StringComparison.Ordinal)
                || trim.Contains("=>", StringComparison.Ordinal))
            {
                return i;
            }
        }

        return Math.Max(0, matchIndex - 2);
    }

    private static int FindSnippetEnd(string[] lines, int start, int matchIndex)
    {
        var depth = 0;
        var sawBrace = false;
        var limit = Math.Min(lines.Length - 1, start + 40);
        for (var i = start; i <= limit; i++)
        {
            foreach (var c in lines[i])
            {
                if (c == '{')
                {
                    depth++;
                    sawBrace = true;
                }
                else if (c == '}')
                {
                    depth--;
                }
            }

            if (sawBrace && depth <= 0 && i >= matchIndex)
                return i;
        }

        var end = matchIndex;
        while (end + 1 < lines.Length && end - matchIndex < 8)
        {
            var next = lines[end + 1].Trim();
            if (next.Length == 0)
                break;
            end++;
            if (next.EndsWith(';') || next.EndsWith('}'))
                break;
        }

        return end;
    }
}

public sealed record PrimitiveImplementationSite(
    string Host,
    string RelativePath,
    string AbsolutePath,
    int Line,
    string Needle,
    string Snippet);

public sealed record PrimitiveImplementationReport(
    string PrimitiveName,
    IReadOnlyList<string> CatalogMethods,
    IReadOnlyList<PrimitiveImplementationSite> Sites,
    string? RepoRoot,
    bool SourceRootFound);
