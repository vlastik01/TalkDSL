using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Platform;

namespace SmalltalkBrowser;

/// <summary>
/// Loads workspace <c>Assets/</c> + <c>Fonts/</c> TTF/OTF files into Avalonia so
/// TalkDSL <c>fontFamily: 'Lobster'</c> resolves to the real face (not Helvetica).
/// Avalonia's <c>file://…ttf</c> FontFamily falls back silently; <c>file://…#Name</c> fails.
/// </summary>
internal sealed class WorkspaceFontCollection : FontCollectionBase
{
    public const string SchemeKey = "fonts:TalkDSLWorkspace";
    public const string AliasesFileName = "font-aliases.txt";

    private static readonly object Gate = new();
    private static string? s_registeredRoot;
    private static WorkspaceFontCollection? s_current;

    private readonly string[] _directories;
    private readonly List<FontFamily> _fontFamilies = new();
    private readonly Dictionary<string, string> _aliasToFamily =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, List<string>> _fileAliases =
        new(StringComparer.OrdinalIgnoreCase);

    private WorkspaceFontCollection(IEnumerable<string> directories)
    {
        _directories = directories
            .Where(Directory.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        foreach (var directory in _directories)
            LoadAliasFile(directory);
    }

    public override Uri Key { get; } = new(SchemeKey, UriKind.Absolute);
    public override int Count => _fontFamilies.Count;
    public override FontFamily this[int index] => _fontFamilies[index];
    public override IEnumerator<FontFamily> GetEnumerator() => _fontFamilies.GetEnumerator();

    /// <summary>
    /// Ensure fonts under the Live project root are registered. Safe to call often.
    /// </summary>
    public static void EnsureRegistered(string projectRoot)
    {
        if (string.IsNullOrWhiteSpace(projectRoot)) return;
        var root = Path.GetFullPath(projectRoot);
        lock (Gate)
        {
            if (string.Equals(s_registeredRoot, root, StringComparison.OrdinalIgnoreCase) &&
                s_current is not null)
                return;

            if (s_current is not null)
            {
                try { FontManager.Current.RemoveFontCollection(s_current.Key); }
                catch { /* collection may already be gone */ }
                s_current = null;
            }

            var dirs = new List<string>();
            var assets = Path.Combine(root, "Assets");
            var fonts = Path.Combine(root, "Fonts");
            if (Directory.Exists(assets)) dirs.Add(assets);
            if (Directory.Exists(fonts)) dirs.Add(fonts);
            if (dirs.Count == 0)
            {
                s_registeredRoot = root;
                return;
            }

            var collection = new WorkspaceFontCollection(dirs);
            FontManager.Current.AddFontCollection(collection);
            s_current = collection;
            s_registeredRoot = root;
        }
    }

    /// <summary>
    /// Map a TalkDSL / MAUI font alias (e.g. Lobster, CourierPrimeBold) to an Avalonia FontFamily.
    /// </summary>
    public static FontFamily? Resolve(string projectRoot, string alias)
    {
        EnsureRegistered(projectRoot);
        var name = alias.Trim().TrimStart('#');
        if (string.IsNullOrWhiteSpace(name)) return null;

        lock (Gate)
        {
            var col = s_current;
            if (col is null) return null;

            if (col.TryResolveFamilyName(name, out var familyName))
                return new FontFamily($"{SchemeKey}#{familyName}");
        }

        return null;
    }

    public override void Initialize(IFontManagerImpl fontManager)
    {
        foreach (var directory in _directories)
        {
            foreach (var file in Directory.EnumerateFiles(directory))
            {
                var ext = Path.GetExtension(file);
                if (!ext.Equals(".ttf", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".otf", StringComparison.OrdinalIgnoreCase))
                    continue;

                using var stream = File.OpenRead(file);
                if (!fontManager.TryCreateGlyphTypeface(stream, FontSimulations.None, out var glyphTypeface) ||
                    glyphTypeface is null)
                    continue;

                var familyName = glyphTypeface.FamilyName;
                AddGlyphTypeface(glyphTypeface);
                RegisterAliases(Path.GetFileNameWithoutExtension(file), familyName);
            }
        }
    }

    public override bool TryGetGlyphTypeface(
        string familyName,
        FontStyle style,
        FontWeight weight,
        FontStretch stretch,
        [NotNullWhen(true)] out IGlyphTypeface? glyphTypeface)
    {
        var key = new FontCollectionKey(style, weight, stretch);
        if (_glyphTypefaceCache.TryGetValue(familyName, out var glyphTypefaces))
        {
            if (glyphTypefaces.TryGetValue(key, out glyphTypeface) && glyphTypeface is not null)
                return true;

            foreach (var candidate in glyphTypefaces.Values)
            {
                if (candidate is null) continue;
                glyphTypeface = candidate;
                return true;
            }
        }

        glyphTypeface = null;
        return false;
    }

    private bool TryResolveFamilyName(string alias, out string familyName)
    {
        if (_aliasToFamily.TryGetValue(alias, out familyName!))
            return true;

        var compact = Compact(alias);
        foreach (var pair in _aliasToFamily)
        {
            if (Compact(pair.Key) == compact)
            {
                familyName = pair.Value;
                return true;
            }
        }

        foreach (var family in _fontFamilies)
        {
            if (family.Name.Equals(alias, StringComparison.OrdinalIgnoreCase) ||
                Compact(family.Name) == compact)
            {
                familyName = family.Name;
                return true;
            }
        }

        familyName = "";
        return false;
    }

    private void RegisterAliases(string leafName, string familyName)
    {
        void Add(string key)
        {
            if (!string.IsNullOrWhiteSpace(key))
                _aliasToFamily[key] = familyName;
        }

        Add(familyName);
        Add(leafName);

        // Lobster-Regular → Lobster; CourierPrime-Bold → CourierPrimeBold / CourierPrime
        var dash = leafName.IndexOf('-');
        if (dash > 0)
        {
            var head = leafName[..dash];
            var tail = leafName[(dash + 1)..];
            Add(head);
            Add(head + tail); // CourierPrime + Bold → CourierPrimeBold
        }

        var under = leafName.IndexOf('_');
        if (under > 0)
            Add(leafName[..under]);

        // MAUI AddFont("MaterialIconsRound-Regular.otf", "MaterialIcons") — PUA glyphs
        // vanish if Live only knows the file stem.
        if (leafName.StartsWith("MaterialIcons", StringComparison.OrdinalIgnoreCase) ||
            familyName.StartsWith("Material Icons", StringComparison.OrdinalIgnoreCase))
            Add("MaterialIcons");

        if (_fileAliases.TryGetValue(leafName, out var aliases))
        {
            foreach (var alias in aliases)
                Add(alias);
        }
    }

    private void LoadAliasFile(string directory)
    {
        var path = Path.Combine(directory, AliasesFileName);
        if (!File.Exists(path))
            return;
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("//"))
                continue;
            var eq = line.IndexOf('=');
            if (eq <= 0)
                continue;
            var alias = line[..eq].Trim();
            var leaf = Path.GetFileNameWithoutExtension(line[(eq + 1)..].Trim());
            if (string.IsNullOrWhiteSpace(alias) || string.IsNullOrWhiteSpace(leaf))
                continue;
            if (!_fileAliases.TryGetValue(leaf, out var list))
            {
                list = new List<string>();
                _fileAliases[leaf] = list;
            }
            if (!list.Contains(alias, StringComparer.OrdinalIgnoreCase))
                list.Add(alias);
        }
    }

    private void AddGlyphTypeface(IGlyphTypeface glyphTypeface)
    {
        var familyName = glyphTypeface.FamilyName;
        var typefaces = _glyphTypefaceCache.GetOrAdd(familyName, _ =>
        {
            _fontFamilies.Add(new FontFamily(Key, familyName));
            return new ConcurrentDictionary<FontCollectionKey, IGlyphTypeface?>();
        });
        typefaces.TryAdd(
            new FontCollectionKey(glyphTypeface.Style, glyphTypeface.Weight, glyphTypeface.Stretch),
            glyphTypeface);
    }

    private static string Compact(string value)
        => new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
}
