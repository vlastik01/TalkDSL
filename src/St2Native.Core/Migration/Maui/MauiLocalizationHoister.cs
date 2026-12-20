using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Resolve MAUI <c>{x:Static strings:AppResources.Key}</c> from <c>*.resx</c>,
/// Material Icons constants, and code-behind <c>CultureInfo.CurrentUICulture.NativeName</c>.
/// </summary>
internal static class MauiLocalizationHoister
{
    private static readonly Regex StaticMarkup = new(
        @"\{x:Static\s+(?:[A-Za-z_][A-Za-z0-9_]*:)?(?<type>[A-Za-z_][A-Za-z0-9_]*)\.(?<key>[A-Za-z_][A-Za-z0-9_]*)\}",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex TranslateMarkup = new(
        @"\{\s*(?:[A-Za-z_][A-Za-z0-9_]*:)?Translate(?:Extension)?\s+(?:Text\s*=\s*)?['""]?(?<key>[A-Za-z_][A-Za-z0-9_.]*)['""]?(?:\s*,\s*StringFormat\s*=\s*'(?<fmt>[^']*)')?\s*\}",
        RegexOptions.Compiled);

    private static readonly Regex MaterialConst = new(
        @"public\s+const\s+string\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*""(?<value>(?:\\.|[^""\\])*)""",
        RegexOptions.Compiled);

    private static readonly Regex CultureAssign = new(
        @"(?<name>[A-Za-z_][A-Za-z0-9_]*)\.Text\s*=\s*CultureInfo\.CurrentUICulture\.NativeName",
        RegexOptions.Compiled);

    public const string UiCultureMarker = "__uiCultureNativeName__";

    /// <summary>
    /// Names <see cref="TalkDSLMvuEmitter"/> already lowers to a stand-in or codepoint.
    /// Leave those markup strings so existing remigrate contracts stay stable.
    /// </summary>
    private static bool EmitterAlreadyMapsMaterialIcon(string name) => name switch
    {
        "TouchApp" or "PlayArrow" or "Pause" or "Replay" or "ChevronRight" or "ShowChart" or
        "Link" or "AccountTree" or "Style" or "ViewAgenda" or "Groups" or "FindInPage" or
        "Opacity" or "Palette" or "RotateRight" or "OpenWith" or "ZoomOutMap" or "Event" or
        "Info" or "Key" or "Mail" or "TaskAlt" or "Schedule" or "DataObject" or "Help" or
        "Share" or "Delete" or "Person" or "Face" or "Pets" or "Backspace" or "ExpandMore" or
        "ExpandLess" or "Calculate" or "LooksOne" or "LooksTwo" or "Looks3" or "LooksThree" or
        "Looks4" or "LooksFour" or "Menu" or "Tab" or "WebAsset" or "Folder" or "Layers" or
        "Article" or "SubdirectoryArrowRight" or "Circle" or "Notes" or "ViewList" or
        "Widgets" or "AltRoute" or "Check" or "Close" or
        "Animation" or "AspectRatio" or "Bolt" or "Checklist" or "CompareArrows" or
        "Devices" or "FormatColorFill" or "ScreenRotation" => true,
        _ => false
    };

    public static void Apply(MauiProjectInfo project)
    {
        var strings = LoadResx(project.RootDirectory);
        var icons = LoadMaterialIcons(project.RootDirectory);
        foreach (var page in project.Pages)
        {
            if (!string.IsNullOrWhiteSpace(page.Title))
                page.Title = Rewrite(page.Title, strings, icons, null);
            if (!string.IsNullOrWhiteSpace(page.FlyoutTitle))
                page.FlyoutTitle = Rewrite(page.FlyoutTitle, strings, icons, null);
            if (!string.IsNullOrWhiteSpace(page.DetailTitle))
                page.DetailTitle = Rewrite(page.DetailTitle, strings, icons, null);
            RewriteTree(page.RootContent, strings, icons, project);
            RewriteTree(page.FlyoutContent, strings, icons, project);
            RewriteTree(page.DetailContent, strings, icons, project);
            StampCultureLabel(page);
        }
    }

    public static string? PickLocalizedImage(string mauiRoot, string leaf)
    {
        var culture = CultureInfo.CurrentUICulture;
        var files = new List<(string Culture, string Path)>();
        foreach (var file in EnumeratePlatformImages(mauiRoot))
        {
            if (!Path.GetFileName(file).Equals(leaf, StringComparison.OrdinalIgnoreCase))
                continue;
            files.Add((CultureOf(file), file));
        }

        if (files.Count == 0)
            return null;

        foreach (var name in CultureChain(culture))
        {
            var hit = files.FirstOrDefault(f => f.Culture.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (hit.Path is not null)
                return hit.Path;
        }

        var english = files.FirstOrDefault(f => f.Culture.Equals("en", StringComparison.OrdinalIgnoreCase));
        if (english.Path is not null)
            return english.Path;
        var neutral = files.FirstOrDefault(f => f.Culture.Length == 0);
        return neutral.Path ?? files[0].Path;
    }

    public static IReadOnlyList<string> LocalizedImageLeaves(string mauiRoot)
    {
        var leaves = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in EnumeratePlatformImages(mauiRoot))
        {
            var leaf = Path.GetFileName(file);
            if (!string.IsNullOrWhiteSpace(leaf))
                leaves.Add(leaf);
        }
        return leaves.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void StampCultureLabel(MauiPageInfo page)
    {
        if (string.IsNullOrWhiteSpace(page.CodeBehindFilePath) || !File.Exists(page.CodeBehindFilePath))
            return;
        var code = File.ReadAllText(page.CodeBehindFilePath);
        foreach (Match match in CultureAssign.Matches(code))
        {
            var name = match.Groups["name"].Value;
            StampNamed(page.RootContent, name);
            StampNamed(page.FlyoutContent, name);
            StampNamed(page.DetailContent, name);
        }
    }

    private static void StampNamed(MauiXamlNode? node, string name)
    {
        if (node is null) return;
        if (node.Attributes.TryGetValue("Name", out var raw) &&
            raw.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            node.Attributes["ssUiCultureNativeName"] = "true";
            node.Attributes["Text"] = UiCultureMarker;
        }
        foreach (var child in node.Children)
            StampNamed(child, name);
        StampNamed(node.ItemTemplate, name);
    }

    private static void RewriteTree(
        MauiXamlNode? node,
        Dictionary<string, Dictionary<string, string>> strings,
        Dictionary<string, string> icons,
        MauiProjectInfo project)
    {
        if (node is null) return;
        // AppResources.AddButton sits next to an unbound Entry. Stamp it before the
        // markup is replaced so remigrate can wire Add Note to the typed text.
        if (node.ElementName.Equals("Button", StringComparison.OrdinalIgnoreCase) &&
            node.Attributes.TryGetValue("Text", out var buttonText) &&
            buttonText.Contains("AppResources.AddButton", StringComparison.OrdinalIgnoreCase))
            node.Attributes["ssAddNoteButton"] = "true";
        foreach (var key in node.Attributes.Keys.ToList())
            node.Attributes[key] = Rewrite(node.Attributes[key], strings, icons, project);
        foreach (var child in node.Children)
            RewriteTree(child, strings, icons, project);
        RewriteTree(node.ItemTemplate, strings, icons, project);
        RewriteTree(node.Header, strings, icons, project);
        RewriteTree(node.Footer, strings, icons, project);
    }

    /// <summary>
    /// <paramref name="project"/> null resolves to plain text (page titles); otherwise localized
    /// keys and per-platform values stay as intent markers and the keys are recorded on the project.
    /// </summary>
    private static string Rewrite(
        string raw,
        Dictionary<string, Dictionary<string, string>> strings,
        Dictionary<string, string> icons,
        MauiProjectInfo? project)
    {
        if (string.IsNullOrEmpty(raw)) return raw;
        if (project is not null ? OnPlatformResolver.TryResolveIntent(raw, out var platformValue)
                                : OnPlatformResolver.TryResolve(raw, out platformValue))
            raw = platformValue;
        if (raw.Contains("Translate", StringComparison.Ordinal))
        {
            raw = TranslateMarkup.Replace(raw, match =>
            {
                var key = match.Groups["key"].Value;
                foreach (var table in TranslateTables(strings))
                {
                    var value = Resolve(table, key, CultureInfo.CurrentUICulture);
                    if (value is null) continue;
                    var fmt = match.Groups["fmt"].Value;
                    if (project is not null && RecordLocalized(project, table, key))
                        return MauiNaming.LocalizedMarker(key, fmt);
                    return fmt.Length > 0 ? fmt.Replace("{0}", value, StringComparison.Ordinal) : value;
                }
                return match.Value;
            });
        }
        if (!raw.Contains("x:Static", StringComparison.OrdinalIgnoreCase))
            return raw;

        return StaticMarkup.Replace(raw, match =>
        {
            var type = match.Groups["type"].Value;
            var key = match.Groups["key"].Value;
            if (type.Equals("MaterialIcons", StringComparison.OrdinalIgnoreCase) &&
                icons.TryGetValue(key, out var glyph) &&
                !EmitterAlreadyMapsMaterialIcon(key))
                return glyph;
            if (strings.TryGetValue(type, out var table))
            {
                var value = Resolve(table, key, CultureInfo.CurrentUICulture);
                if (value is not null)
                    return project is not null && RecordLocalized(project, table, key)
                        ? MauiNaming.LocalizedMarker(key, null)
                        : value;
            }
            return match.Value;
        });
    }

    private static readonly Regex SymbolKey = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

    /// <summary>Copies every culture's value for <paramref name="key"/> onto the project; false if the key can't be a symbol.</summary>
    private static bool RecordLocalized(MauiProjectInfo project, Dictionary<string, string> table, string key)
    {
        if (!SymbolKey.IsMatch(key)) return false;
        foreach (var (entry, value) in table)
        {
            var nl = entry.IndexOf('\n');
            if (nl < 0 || !entry[(nl + 1)..].Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
            var culture = entry[..nl];
            if (!project.LocalizedStrings.TryGetValue(culture, out var byKey))
                project.LocalizedStrings[culture] = byKey = new SortedDictionary<string, string>(StringComparer.Ordinal);
            byKey[key] = value;
        }
        return true;
    }

    /// <summary>A <c>TranslateExtension</c> reads one ResourceManager; prefer the conventional resx names.</summary>
    private static IEnumerable<Dictionary<string, string>> TranslateTables(
        Dictionary<string, Dictionary<string, string>> strings)
    {
        string[] preferred = ["Resources", "AppResources", "Strings", "Resource"];
        foreach (var name in preferred)
        {
            if (strings.TryGetValue(name, out var table))
                yield return table;
        }
        foreach (var (name, table) in strings)
        {
            if (!preferred.Contains(name, StringComparer.OrdinalIgnoreCase))
                yield return table;
        }
    }

    private static string? Resolve(
        Dictionary<string, string> table,
        string key,
        CultureInfo culture)
    {
        foreach (var name in CultureChain(culture))
        {
            if (TryGet(table, name, key, out var value))
                return value;
        }
        return TryGet(table, "", key, out var neutral) ? neutral : null;
    }

    private static bool TryGet(Dictionary<string, string> table, string culture, string key, out string value)
    {
        value = "";
        return table.TryGetValue(culture + "\n" + key, out value!);
    }

    private static IEnumerable<string> CultureChain(CultureInfo culture)
    {
        for (var current = culture; current is not null && !current.Equals(CultureInfo.InvariantCulture); current = current.Parent)
        {
            if (!string.IsNullOrWhiteSpace(current.Name))
                yield return current.Name;
            if (current.Parent is null || current.Parent.Equals(current))
                break;
        }
    }

    private static Dictionary<string, Dictionary<string, string>> LoadResx(string root)
    {
        var tables = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(root))
            return tables;

        foreach (var file in Directory.EnumerateFiles(root, "*.resx", SearchOption.AllDirectories))
        {
            if (IsIgnored(root, file))
                continue;
            var name = Path.GetFileNameWithoutExtension(file);
            var dot = name.LastIndexOf('.');
            var type = dot > 0 ? name[..dot] : name;
            var culture = dot > 0 ? name[(dot + 1)..] : "";
            if (!tables.TryGetValue(type, out var table))
            {
                table = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                tables[type] = table;
            }
            foreach (var (key, value) in ReadResx(file))
                table[culture + "\n" + key] = value;
        }
        return tables;
    }

    private static List<(string Key, string Value)> ReadResx(string path)
    {
        var rows = new List<(string, string)>();
        try
        {
            var doc = XDocument.Load(path);
            foreach (var data in doc.Root?.Elements("data") ?? Enumerable.Empty<XElement>())
            {
                var key = data.Attribute("name")?.Value;
                var value = data.Element("value")?.Value;
                if (string.IsNullOrWhiteSpace(key) || value is null)
                    continue;
                rows.Add((key, value));
            }
        }
        catch
        {
            // Unreadable resx stays unresolved; the page keeps the markup.
        }
        return rows;
    }

    private static Dictionary<string, string> LoadMaterialIcons(string root)
    {
        var icons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(root))
            return icons;
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            if (IsIgnored(root, file))
                continue;
            var text = File.ReadAllText(file);
            if (!text.Contains("class MaterialIcons", StringComparison.Ordinal))
                continue;
            foreach (Match match in MaterialConst.Matches(text))
                icons[match.Groups["name"].Value] = Unescape(match.Groups["value"].Value);
        }
        return icons;
    }

    private static string Unescape(string raw)
    {
        return Regex.Replace(raw, @"\\u([0-9A-Fa-f]{4})", m =>
            ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString())
            .Replace("\\\"", "\"")
            .Replace("\\\\", "\\");
    }

    private static IEnumerable<string> EnumeratePlatformImages(string root)
    {
        var platforms = Path.Combine(root, "Platforms");
        if (!Directory.Exists(platforms))
            yield break;
        foreach (var file in Directory.EnumerateFiles(platforms, "*.*", SearchOption.AllDirectories))
        {
            if (IsIgnored(root, file))
                continue;
            var ext = Path.GetExtension(file);
            if (ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".webp", StringComparison.OrdinalIgnoreCase))
                yield return file;
        }
    }

    private static string CultureOf(string path)
    {
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = parts.Length - 2; i >= 0; i--)
        {
            var folder = parts[i];
            if (folder.EndsWith(".lproj", StringComparison.OrdinalIgnoreCase))
                return folder[..^".lproj".Length];
            if (folder.StartsWith("drawable-", StringComparison.OrdinalIgnoreCase))
                return AndroidCulture(folder["drawable-".Length..]);
            if (folder.Equals("Images", StringComparison.OrdinalIgnoreCase) && i + 1 < parts.Length - 1)
                return parts[i + 1];
        }
        return "";
    }

    private static string AndroidCulture(string qualifier)
    {
        var bits = qualifier.Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (bits.Length == 0) return "";
        if (bits.Length == 1) return bits[0];
        if (bits[1].StartsWith("r", StringComparison.OrdinalIgnoreCase) && bits[1].Length > 1)
            return bits[0] + "-" + bits[1][1..];
        return bits[0];
    }

    private static bool IsIgnored(string root, string filePath)
    {
        var rel = Path.GetRelativePath(root, filePath).Replace('\\', '/');
        return rel.Split('/').Any(s =>
            s.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("obj", StringComparison.OrdinalIgnoreCase) ||
            s.Equals(".git", StringComparison.OrdinalIgnoreCase));
    }
}
