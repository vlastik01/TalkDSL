using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace St2Native.Core.Migration.Xamarin;

/// <summary>A file outside the project folder that a Xamarin project pulls in with <c>&lt;Link&gt;</c>.</summary>
public sealed record XamarinLinkedItem(string ItemType, string SourcePath, string LinkPath);

/// <summary>An assembly referenced by file path (<c>&lt;Reference&gt;&lt;HintPath&gt;</c>), not through NuGet.</summary>
public sealed record XamarinFileReference(string Name, string HintPath);

/// <summary>A static library the iOS head links (<c>NativeReference</c> or <c>MtouchExtraArgs</c>), path relative to the head.</summary>
public sealed record XamarinIosNativeLibrary(string Path, bool IsCxx, bool ForceLoad, IReadOnlyList<string> Frameworks);

/// <summary>
/// Build items a Xamarin project declares explicitly that the SDK-style MAUI projects do not pick up by globbing:
/// linked files, file-path assembly references, and native libraries.
/// </summary>
public static class XamarinProjectItems
{
    private static readonly HashSet<string> LinkedItemTypes = new(StringComparer.Ordinal)
    {
        "Compile", "EmbeddedResource", "Content", "AndroidAsset", "AndroidResource", "AndroidNativeLibrary",
        "BundleResource", "ImageAsset", "InterfaceDefinition",
    };

    /// <summary>Items whose file lives outside the project folder, with the path the project gave them (<c>Link</c>).</summary>
    public static List<XamarinLinkedItem> ReadLinkedItems(string csproj)
    {
        var dir = Path.GetDirectoryName(csproj)!;
        var items = new List<XamarinLinkedItem>();
        foreach (var e in Items(csproj).Where(e => LinkedItemTypes.Contains(e.Name.LocalName)))
        {
            var include = (string?)e.Attribute("Include");
            if (string.IsNullOrWhiteSpace(include) || include.Contains('*') || include.Contains("$("))
                continue;
            var source = Path.GetFullPath(Path.Combine(dir, ToLocal(include)));
            if (!Path.GetRelativePath(dir, source).StartsWith("..", StringComparison.Ordinal) || !File.Exists(source))
                continue;
            var link = (string?)e.Attribute("Link") ?? e.Elements().FirstOrDefault(c => c.Name.LocalName == "Link")?.Value.Trim();
            items.Add(new XamarinLinkedItem(e.Name.LocalName, source,
                string.IsNullOrWhiteSpace(link) ? Path.GetFileName(source) : link.Replace('\\', '/')));
        }
        return items;
    }

    /// <summary>Shared projects (<c>.shproj</c>) the project pulls in with <c>&lt;Import Project="….projitems"&gt;</c>, as full paths.</summary>
    public static List<string> ReadSharedProjectImports(string csproj)
    {
        var dir = Path.GetDirectoryName(csproj)!;
        try
        {
            return XDocument.Load(csproj).Descendants()
                .Where(e => e.Name.LocalName == "Import")
                .Select(e => (string?)e.Attribute("Project"))
                .Where(p => p is not null && p.EndsWith(".projitems", StringComparison.OrdinalIgnoreCase) && !p.Contains("$("))
                .Select(p => Path.GetFullPath(Path.Combine(dir, ToLocal(p!))))
                .Where(File.Exists)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (System.Xml.XmlException)
        {
            return [];
        }
    }

    /// <summary>
    /// Files a shared project contributes, with their path relative to the shared project folder. Wildcard includes
    /// take every file in the folder except the <c>.shproj</c> / <c>.projitems</c> themselves.
    /// </summary>
    public static List<(string ItemType, string SourcePath, string RelativePath)> ReadSharedProjectItems(string projitems)
    {
        var dir = Path.GetDirectoryName(projitems)!;
        var result = new List<(string, string, string)>();
        var wildcard = false;
        foreach (var e in Items(projitems).Where(e => e.Parent?.Name.LocalName == "ItemGroup" && e.Name.LocalName != "Folder"))
        {
            var include = ((string?)e.Attribute("Include"))?.Replace("$(MSBuildThisFileDirectory)", "");
            if (string.IsNullOrWhiteSpace(include) || include.Contains("$("))
                continue;
            if (include.Contains('*'))
            {
                wildcard = true;
                continue;
            }
            var source = Path.GetFullPath(Path.Combine(dir, ToLocal(include)));
            if (File.Exists(source))
                result.Add((e.Name.LocalName, source, Path.GetRelativePath(dir, source).Replace('\\', '/')));
        }

        if (wildcard)
        {
            foreach (var file in XamarinProjectScanner.EnumerateFiles(dir, "*"))
            {
                if (Path.GetExtension(file).ToLowerInvariant() is ".shproj" or ".projitems" || result.Any(r => SamePath(r.Item2, file)))
                    continue;
                var type = Path.GetExtension(file).ToLowerInvariant() switch { ".cs" => "Compile", ".xaml" => "EmbeddedResource", _ => "None" };
                result.Add((type, file, Path.GetRelativePath(dir, file).Replace('\\', '/')));
            }
        }
        return result;
    }

    /// <summary><c>&lt;Reference&gt;</c> items with a <c>HintPath</c> outside a NuGet <c>packages</c> folder.</summary>
    public static List<XamarinFileReference> ReadFileReferences(string csproj) =>
        Items(csproj)
            .Where(e => e.Name.LocalName == "Reference")
            .Select(e => (Name: ((string?)e.Attribute("Include"))?.Split(',')[0].Trim(),
                Hint: e.Elements().FirstOrDefault(c => c.Name.LocalName == "HintPath")?.Value.Trim()))
            .Where(r => !string.IsNullOrEmpty(r.Name) && !string.IsNullOrEmpty(r.Hint)
                && !Regex.IsMatch(r.Hint!, @"(^|[\\/])packages[\\/]", RegexOptions.IgnoreCase))
            .Select(r => new XamarinFileReference(r.Name!, r.Hint!.Replace('\\', '/')))
            .ToList();

    /// <summary><c>AndroidNativeLibrary</c> items inside the project folder, relative to it.</summary>
    public static List<string> ReadAndroidNativeLibraries(string csproj)
    {
        var dir = Path.GetDirectoryName(csproj)!;
        return Items(csproj)
            .Where(e => e.Name.LocalName == "AndroidNativeLibrary")
            .Select(e => (string?)e.Attribute("Include"))
            .Where(i => !string.IsNullOrWhiteSpace(i) && !i!.StartsWith("..", StringComparison.Ordinal))
            .Select(i => i!.Replace('\\', '/'))
            .Where(i => i.Contains('*') || File.Exists(Path.Combine(dir, i)))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Static libraries the iOS head links: <c>NativeReference</c> items plus the <c>-force_load</c> / <c>-l</c> libraries in
    /// <c>MtouchExtraArgs</c> (.NET for iOS ignores <c>-gcc_flags</c>, so they must become <c>NativeReference</c> items).
    /// </summary>
    public static List<XamarinIosNativeLibrary> ReadIosNativeLibraries(string csproj)
    {
        var dir = Path.GetDirectoryName(csproj)!;
        var result = new List<XamarinIosNativeLibrary>();
        foreach (var e in Items(csproj).Where(e => e.Name.LocalName == "NativeReference"))
        {
            var include = (string?)e.Attribute("Include");
            if (string.IsNullOrWhiteSpace(include) || !File.Exists(Path.Combine(dir, ToLocal(include))))
                continue;
            string? Meta(string name) => e.Elements().FirstOrDefault(c => c.Name.LocalName == name)?.Value.Trim();
            result.Add(new XamarinIosNativeLibrary(include.Replace('\\', '/'),
                string.Equals(Meta("IsCxx"), "true", StringComparison.OrdinalIgnoreCase),
                string.Equals(Meta("ForceLoad"), "true", StringComparison.OrdinalIgnoreCase),
                (Meta("Frameworks") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        }

        foreach (var args in Items(csproj).Where(e => e.Name.LocalName == "MtouchExtraArgs").Select(e => e.Value).Distinct())
        {
            var tokens = args.Replace('"', ' ').Split((char[])[' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            var cxx = tokens.Contains("-cxx");
            var frameworks = new List<string>();
            var forceLoaded = new List<string>();
            var searchDirs = new List<string>();
            var libs = new List<string>();
            for (var i = 0; i < tokens.Length; i++)
            {
                var t = tokens[i];
                if (t == "-framework" && i + 1 < tokens.Length)
                    frameworks.Add(tokens[++i]);
                else if (t == "-force_load" && i + 1 < tokens.Length)
                    forceLoaded.Add(ProjectRelative(tokens[++i]));
                else if (t.StartsWith("-L", StringComparison.Ordinal) && t.Length > 2)
                    searchDirs.Add(ProjectRelative(t[2..]));
                else if (t.StartsWith("-l", StringComparison.Ordinal) && t.Length > 2)
                    libs.Add(t[2..]);
            }

            var paths = forceLoaded.Select(p => (Path: p, Force: true)).ToList();
            foreach (var lib in libs)
            {
                var found = searchDirs.Select(d => (d.Length == 0 ? "" : d.TrimEnd('/') + "/") + $"lib{lib}.a")
                    .FirstOrDefault(p => File.Exists(Path.Combine(dir, p)));
                if (found is not null && paths.All(p => !SamePath(p.Path, found)))
                    paths.Add((found, false));
            }
            foreach (var (path, force) in paths)
            {
                if (File.Exists(Path.Combine(dir, path)) && result.All(r => !SamePath(r.Path, path)))
                    result.Add(new XamarinIosNativeLibrary(path, cxx, force, frameworks));
            }
        }
        return result;
    }

    private static string ProjectRelative(string path) =>
        Regex.Replace(path, @"^(\$\{ProjectDir\}|\$\(ProjectDir\)|\$\(MSBuildProjectDirectory\))[\\/]*", "").Replace('\\', '/');

    private static bool SamePath(string a, string b) =>
        string.Equals(a.Replace('\\', '/').TrimStart('.', '/'), b.Replace('\\', '/').TrimStart('.', '/'), StringComparison.OrdinalIgnoreCase);

    private static string ToLocal(string include) => include.Replace('\\', Path.DirectorySeparatorChar);

    private static IEnumerable<XElement> Items(string csproj)
    {
        try
        {
            return XDocument.Load(csproj).Descendants().Where(e => e.Parent?.Name.LocalName is "ItemGroup" or "PropertyGroup").ToList();
        }
        catch (System.Xml.XmlException)
        {
            return [];
        }
    }
}
