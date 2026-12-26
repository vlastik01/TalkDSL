using System.Text.RegularExpressions;

namespace St2Native.Core.Emitters;

/// <summary>
/// The native runtimes carry a renderer for every catalog widget. An app only creates the kinds its
/// <c>.st</c> code builds, and the emitted code names each one literally
/// (<c>TalkDSLWidget("Label")</c>, or Standalone-scrubbed <c>Widget("Label")</c>),
/// so the renderers for other kinds are dead code. This drops their arms from the renderer's kind
/// switch and then any renderer declaration nothing kept refers to.
/// When the output creates a widget from a computed kind, or the runtime has a shape this does not
/// recognise, the text is returned unchanged.
/// </summary>
public static class WidgetRuntimePruner
{
    private sealed record Language(
        Regex Switch,
        string ArmIndent,
        Regex ArmLabel,
        string EndArm,
        Regex? Declaration,
        string DeclarationIndent,
        bool AnnotationsAbove);

    private static readonly Language Swift = new(
        new Regex(@"^\s*switch node\.kind \{$"),
        "        ",
        new Regex(@"^case (?<labels>(?:""[^""]+""\s*,\s*)*""[^""]+"")\s*:"),
        "default:",
        new Regex(@"^(?:private |fileprivate )?(?:final )?(?:struct|class|enum) (?<name>Ss\w*)\b.*\{$"),
        "",
        false);

    private static readonly Language Kotlin = new(
        new Regex(@"^\s*(?:val \w+(?:: \w+)? = )?when \(node\.kind\) \{$"),
        "        ",
        new Regex(@"^(?<labels>(?:""[^""]+""\s*,\s*)*""[^""]+"")\s*->"),
        "else",
        new Regex(@"^(?:private |internal )?fun (?:<[^>]+> )?(?<name>TalkDSL\w+)\(.*\{$"),
        "",
        true);

    private static readonly Language CSharp = new(
        new Regex(@"^\s*switch \(node\.Kind\)$"),
        "            ",
        new Regex(@"^case (?<labels>""[^""]+"")\s*:"),
        "default:",
        new Regex(@"^    private (?:static )?[\w<>\[\]?, ]+ (?<name>\w+)\([^;]*\)$"),
        "    ",
        false);

    // Existing emits TalkDSLWidget("Kind"); Standalone brand-scrub rewrites that to Widget("Kind").
    private static readonly Regex LiteralKind = new(@"\b(?:TalkDSL)?Widget\(\s*""(?<kind>[A-Za-z_]\w*)""", RegexOptions.Compiled);
    private static readonly Regex ComputedKind = new(@"\b(?:TalkDSL)?Widget\(\s*(?![""\s)])(?!(?:val|var|string|String)\s)", RegexOptions.Compiled);

    /// <summary>Widget kinds created in <paramref name="emitted"/>, or null when one is computed at run time.</summary>
    public static HashSet<string>? KindsUsed(IEnumerable<string> emitted)
    {
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var text in emitted)
        {
            if (ComputedKind.IsMatch(text))
                return null;
            foreach (Match m in LiteralKind.Matches(text))
                kinds.Add(m.Groups["kind"].Value);
        }
        return kinds;
    }

    public static string PruneSwift(string runtime, IReadOnlySet<string>? used, IEnumerable<string>? otherFiles = null)
        => Prune(runtime, used, otherFiles, Swift);

    public static string PruneKotlin(string runtime, IReadOnlySet<string>? used, IEnumerable<string>? otherFiles = null)
        => Prune(runtime, used, otherFiles, Kotlin);

    public static string PruneCSharp(string runtime, IReadOnlySet<string>? used, IEnumerable<string>? otherFiles = null)
        => Prune(runtime, used, otherFiles, CSharp);

    private static string Prune(string runtime, IReadOnlySet<string>? used, IEnumerable<string>? otherFiles, Language lang)
    {
        if (used is null)
            return runtime;
        var newline = runtime.Contains("\r\n") ? "\r\n" : "\n";
        var lines = runtime.Split(newline).ToList();
        if (!PruneKindSwitch(lines, used, lang))
            return runtime;
        if (lang.Declaration is not null)
            PruneUnreferenced(lines, lang, otherFiles ?? []);
        return string.Join(newline, lines);
    }

    /// <summary>
    /// Drop the arms whose kinds are all unused. False when the switch is missing or has a shape this
    /// cannot follow safely.
    /// </summary>
    private static bool PruneKindSwitch(List<string> lines, IReadOnlySet<string> used, Language lang)
    {
        var start = lines.FindIndex(l => lang.Switch.IsMatch(l));
        if (start < 0 || lines.FindIndex(start + 1, l => lang.Switch.IsMatch(l)) >= 0)
            return false;

        var indent = lang.ArmIndent;
        var arms = new List<(int From, int To, HashSet<string> Kinds)>();
        var end = -1;
        for (var i = start + 1; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Trim().Length == 0)
                continue;
            var depth = line.Length - line.TrimStart().Length;
            if (depth < indent.Length)
            {
                if (line.Trim() == "{" && arms.Count == 0)
                    continue;
                end = i;
                break;
            }
            if (depth > indent.Length)
                continue;
            var arm = line[indent.Length..];
            if (arms.Count > 0 && (arm.StartsWith("//", StringComparison.Ordinal) || arm[0] is '{' or '}' or ')' or ']'))
                continue;
            if (arm.StartsWith(lang.EndArm, StringComparison.Ordinal))
            {
                end = i;
                break;
            }
            var label = lang.ArmLabel.Match(arm);
            if (!label.Success)
                return false;
            var kinds = Regex.Matches(label.Groups["labels"].Value, @"""([^""]+)""").Select(m => m.Groups[1].Value);
            if (arms.Count > 0)
                arms[^1] = arms[^1] with { To = i };
            arms.Add((i, -1, kinds.ToHashSet(StringComparer.Ordinal)));
        }
        if (end < 0 || arms.Count == 0)
            return false;
        arms[^1] = arms[^1] with { To = end };

        // Stacked C# labels (`case "A":` directly above `case "B":`) share the body below them.
        for (var a = arms.Count - 2; a >= 0; a--)
        {
            var labelOnly = lines.Skip(arms[a].From + 1).Take(arms[a].To - arms[a].From - 1).All(l => l.Trim().Length == 0);
            if (!labelOnly)
                continue;
            arms[a + 1].Kinds.UnionWith(arms[a].Kinds);
            arms[a] = arms[a] with { Kinds = arms[a + 1].Kinds };
        }

        var bodies = arms.Select(a => string.Join("\n", lines.Skip(a.From).Take(a.To - a.From))).ToList();
        if (bodies.Any(b => Regex.IsMatch(b, @"\bfallthrough\b")))
            return false;

        var keep = arms.Select(a => a.Kinds.Any(used.Contains)).ToArray();
        for (var changed = true; changed;)
        {
            changed = false;
            for (var a = 0; a < arms.Count; a++)
            {
                if (!keep[a])
                    continue;
                foreach (Match jump in Regex.Matches(bodies[a], @"\bgoto case ""([^""]+)"""))
                {
                    var target = arms.FindIndex(t => t.Kinds.Contains(jump.Groups[1].Value));
                    if (target < 0)
                        return false;
                    if (!keep[target])
                        changed = keep[target] = true;
                }
            }
        }

        for (var a = arms.Count - 1; a >= 0; a--)
        {
            if (!keep[a])
                lines.RemoveRange(arms[a].From, arms[a].To - arms[a].From);
        }
        return true;
    }

    /// <summary>Remove renderer declarations that neither kept code nor <paramref name="otherFiles"/> name.</summary>
    private static void PruneUnreferenced(List<string> lines, Language lang, IEnumerable<string> otherFiles)
    {
        var close = lang.DeclarationIndent + "}";
        var open = lang.DeclarationIndent + "{";
        var blocks = new List<(string Name, int From, int To)>();
        for (var i = 0; i < lines.Count; i++)
        {
            var m = lang.Declaration!.Match(lines[i]);
            if (!m.Success)
                continue;
            var bodyStart = i + 1;
            if (!lines[i].TrimEnd().EndsWith('{'))
            {
                if (bodyStart >= lines.Count || lines[bodyStart] != open)
                    continue;
                bodyStart++;
            }
            var last = lines.FindIndex(bodyStart, l => l == close);
            if (last < 0)
                return;
            var from = i;
            while (lang.AnnotationsAbove && from > 0 && lines[from - 1].StartsWith('@'))
                from--;
            blocks.Add((m.Groups["name"].Value, from, last + 1));
            i = last;
        }
        if (blocks.Count == 0)
            return;

        var inBlock = new bool[lines.Count];
        foreach (var b in blocks)
            for (var i = b.From; i < b.To; i++)
                inBlock[i] = true;
        var roots = string.Join("\n", lines.Where((_, i) => !inBlock[i]).Concat(otherFiles));
        var text = blocks.ToDictionary(b => b, b => string.Join("\n", lines.Skip(b.From).Take(b.To - b.From)));

        static bool Names(string body, string name) => Regex.IsMatch(body, @"\b" + Regex.Escape(name) + @"\b");
        var kept = new HashSet<string>(blocks.Where(b => Names(roots, b.Name)).Select(b => b.Name), StringComparer.Ordinal);
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var b in blocks)
            {
                if (kept.Contains(b.Name))
                    continue;
                if (blocks.Any(k => kept.Contains(k.Name) && Names(text[k], b.Name)))
                    changed |= kept.Add(b.Name);
            }
        }

        foreach (var b in blocks.Where(b => !kept.Contains(b.Name)).OrderByDescending(b => b.From))
            lines.RemoveRange(b.From, b.To - b.From);
    }
}
