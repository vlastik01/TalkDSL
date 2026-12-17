using System.Text;
using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// <c>PushModalAsync</c> / <c>PopModalAsync</c> remigrates as one MVU page key.
/// The shell <c>match:</c>es <c>#page</c> (a block <c>ifTrue:</c> assign does not update the method).
/// Open uses <c>ModalPageChrome withModal: #push</c> (slide up); dismiss uses
/// <c>withModalPop:</c> (slide down then <c>#modalPopFinished</c>).
/// </summary>
internal static class TalkDSLModalPageEmitter
{
    public static bool TryAppendShell(
        MauiProjectInfo project,
        StringBuilder appSb,
        out string entryClassName)
    {
        entryClassName = "";
        if (!project.UsesModalNavigation || project.Pages.Count < 2)
            return false;

        var modalType = FindModalPageType(project);
        var modal = project.Pages.FirstOrDefault(p =>
                        p.PageName.Equals(modalType, StringComparison.OrdinalIgnoreCase))
                    ?? project.Pages.FirstOrDefault(p =>
                        !p.PageName.Equals(project.EntryPageName, StringComparison.OrdinalIgnoreCase))
                    ?? project.Pages[^1];
        var entry = project.Pages.FirstOrDefault(p =>
                        p.PageName.Equals(project.EntryPageName, StringComparison.OrdinalIgnoreCase))
                    ?? project.Pages[0];

        var shellName = project.ProjectName.EndsWith("App", StringComparison.Ordinal)
            ? project.ProjectName
            : project.ProjectName + "App";
        if (project.Pages.Any(p => p.AppClassName.Equals(shellName, StringComparison.Ordinal)))
            shellName += "Nav";

        var listKey = PageKey(entry.PageName);
        var detailKey = PageKey(modal.PageName);
        var seeds = ReadSeeds(entry.CodeBehindFilePath);
        var copyKeys = seeds.SelectMany(s => s.Keys)
            .Concat(BindingKeys(modal.RootContent))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();

        appSb.AppendLine();
        appSb.AppendLine($"\"PushModalAsync / PopModalAsync — {shellName} (ModalPageChrome slide up/down).\"");
        appSb.AppendLine($"SmalltalkMVUApp subclass: #{shellName}");
        appSb.AppendLine("    instanceVariableNames: ''");
        appSb.AppendLine("    classVariableNames: ''.");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> init [");
        appSb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        appSb.AppendLine("    ^ #{");
        appSb.AppendLine($"        #page -> #{listKey}.");
        appSb.AppendLine($"        #items -> {SeedExpression(seeds)}.");
        foreach (var key in copyKeys)
            appSb.AppendLine($"        #{key} -> ''.");
        appSb.AppendLine("        #isDarkTheme -> false.");
        appSb.AppendLine("        #modalTransition -> #none");
        appSb.AppendLine("    }");
        appSb.AppendLine("]");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> update: msg model: model [");
        appSb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        appSb.AppendLine("    | rawType msgType |");
        appSb.AppendLine("    rawType := msg at: #type.");
        appSb.AppendLine("    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].");
        appSb.AppendLine("    ^ msgType match: #{");
        appSb.AppendLine("        #pushModal -> [");
        appSb.AppendLine("            | item next |");
        appSb.AppendLine("            item := msg at: #value.");
        appSb.AppendLine($"            next := model at: #page putImmutable: #{detailKey}.");
        foreach (var key in copyKeys)
            appSb.AppendLine($"            next := next at: #{key} putImmutable: (item at: #{key}).");
        appSb.AppendLine("            ModalPageChrome withModal: #push model: next");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #dismissButtonClicked -> [");
        appSb.AppendLine("            ModalPageChrome withModalPop: model");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #popModal -> [");
        appSb.AppendLine("            ModalPageChrome withModalPop: model");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #modalPopFinished -> [");
        appSb.AppendLine("            | next |");
        appSb.AppendLine($"            next := model at: #page putImmutable: #{listKey}.");
        appSb.AppendLine("            next at: #modalTransition putImmutable: #none");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #_ -> [ model ]");
        appSb.AppendLine("    }");
        appSb.AppendLine("]");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> view: model dispatch: dispatch [");
        appSb.AppendLine("    <protocol: 'ui-views'>");
        appSb.AppendLine("    | page base |");
        appSb.AppendLine("    \"MAUI PushModalAsync keeps the list under the sliding modal page.\"");
        appSb.AppendLine($"    base := {entry.AppClassName} new view: model dispatch: dispatch.");
        appSb.AppendLine("    page := model at: #page.");
        appSb.AppendLine($"    ((page asString) = '{detailKey}') ifFalse: [ ^ base ].");
        appSb.AppendLine("    ^ ModalPageChrome");
        appSb.AppendLine("        stackBase: base");
        appSb.AppendLine($"        modal: ({modal.AppClassName} new view: model dispatch: dispatch)");
        appSb.AppendLine("        model: model");
        appSb.AppendLine("]");

        entryClassName = shellName;
        return true;
    }

    public static string? SeedExpressionForPage(string? codeBehindPath)
    {
        var seeds = ReadSeeds(codeBehindPath);
        return seeds.Count == 0 ? null : SeedExpression(seeds);
    }

    private static string SeedExpression(List<Dictionary<string, string>> seeds)
    {
        if (seeds.Count == 0)
            return "#( )";
        var expr = "#( )";
        foreach (var seed in seeds)
        {
            var pairs = string.Join(". ", seed.OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => $"#{kv.Key} -> {kv.Value}"));
            expr = $"({expr} addImmutable: #{{ {pairs} }})";
        }
        return expr;
    }

    private static List<Dictionary<string, string>> ReadSeeds(string? codeBehindPath)
    {
        var seeds = new List<Dictionary<string, string>>();
        if (string.IsNullOrWhiteSpace(codeBehindPath) || !File.Exists(codeBehindPath))
            return seeds;
        var text = File.ReadAllText(codeBehindPath);
        foreach (Match block in Regex.Matches(text, @"new\s+[A-Za-z_][A-Za-z0-9_\.]*\s*\{([^{}]*)\}", RegexOptions.Singleline))
        {
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match prop in Regex.Matches(
                         block.Groups[1].Value,
                         @"([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(""[^""]*""|-?\d+(?:\.\d+)?|true|false)",
                         RegexOptions.IgnoreCase))
            {
                var key = MauiNaming.ToCamelCase(prop.Groups[1].Value);
                var raw = prop.Groups[2].Value;
                fields[key] = raw.StartsWith('"')
                    ? MauiNaming.EscapeSmalltalkString(raw[1..^1])
                    : raw;
            }
            if (fields.TryGetValue("forename", out var fore) &&
                fields.TryGetValue("surname", out var sur) &&
                !fields.ContainsKey("fullname"))
            {
                var full = (UnquoteSeed(fore) + " " + UnquoteSeed(sur)).Trim();
                fields["fullname"] = MauiNaming.EscapeSmalltalkString(full);
            }
            if (fields.Count == 0)
                continue;
            if (fields.TryGetValue("name", out var nameLit) && !fields.ContainsKey("initials"))
            {
                var name = nameLit.Trim('\'');
                fields["initials"] = MauiNaming.EscapeSmalltalkString(Initials(name));
            }
            seeds.Add(fields);
        }
        return seeds;
    }

    private static string UnquoteSeed(string lit)
    {
        var t = lit.Trim();
        if (t.Length >= 2 && t[0] == '\'' && t[^1] == '\'')
            return t[1..^1].Replace("''", "'");
        return t;
    }

    private static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var sb = new StringBuilder();
        foreach (var part in parts)
        {
            if (part.Length > 0)
                sb.Append(char.ToUpperInvariant(part[0]));
        }
        return sb.ToString();
    }

    private static IEnumerable<string> BindingKeys(MauiXamlNode? node)
    {
        if (node is null)
            yield break;
        foreach (var binding in node.Bindings.Values)
        {
            if (string.IsNullOrWhiteSpace(binding.Path) || binding.Path == ".")
                continue;
            yield return MauiNaming.ToCamelCase(binding.Path);
        }
        foreach (var child in node.Children)
        {
            foreach (var key in BindingKeys(child))
                yield return key;
        }
    }

    private static string? FindModalPageType(MauiProjectInfo project)
    {
        foreach (var page in project.Pages)
        {
            if (string.IsNullOrWhiteSpace(page.CodeBehindFilePath) || !File.Exists(page.CodeBehindFilePath))
                continue;
            var text = File.ReadAllText(page.CodeBehindFilePath);
            var match = Regex.Match(text, @"PushModalAsync\s*\(\s*new\s+([A-Za-z_][A-Za-z0-9_]*)");
            if (match.Success)
                return match.Groups[1].Value;
        }
        return null;
    }

    private static string PageKey(string pageName)
    {
        var key = pageName.EndsWith("Page", StringComparison.OrdinalIgnoreCase) && pageName.Length > 4
            ? pageName[..^4]
            : pageName;
        return MauiNaming.ToCamelCase(key);
    }
}
