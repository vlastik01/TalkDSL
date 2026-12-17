using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// One indented row in a MAUI reflection class-hierarchy tree (<c>ClassHierarchyPage.cs</c>).
/// </summary>
public sealed record MauiHierarchyEntry(string Name, int Level, bool IsAbstract);

/// <summary>
/// Metadata extracted from a code-only C# <c>ContentPage</c> that reflects over
/// <c>Microsoft.Maui.Controls</c> exported types and renders an indented hierarchy list.
/// </summary>
public sealed class MauiCodeOnlyClassHierarchyInfo
{
    public string SourceFile { get; set; } = string.Empty;
    public string PageClassName { get; set; } = "ClassHierarchyPage";
    public string Eyebrow { get; set; } = ".NET MAUI · REFLECTION";
    public string Title { get; set; } = "Class hierarchy";
    public string Lead { get; set; } =
        "The public top-level types in Microsoft.Maui.Controls, each indented under its base class. Abstract and static classes, which you can't create, are highlighted.";
    public string AbstractLegend { get; set; } = "Abstract or static classes";
    public string OtherLegend { get; set; } = "Other types";
    public string? AssemblyPath { get; set; }
    public List<MauiHierarchyEntry> Entries { get; } = new();
}

/// <summary>
/// Detects code-only C# reflection <c>ContentPage</c> apps (e.g. MAUI <c>ClassHierarchy</c>)
/// and extracts the <c>Microsoft.Maui.Controls</c> type tree at migration time using pure PE
/// metadata (<see cref="PEReader"/> / <see cref="MetadataReader"/>) so emitted TalkDSL is 100%
/// pure, AOT-safe, and reflection-free across Live, Android, iOS, and Desktop.
/// </summary>
public static class MauiClassHierarchyExtractor
{
    private static readonly Regex ContentPageClassRegex = new(
        @"\bclass\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*:\s*(?:Microsoft\.Maui\.Controls\.)?ContentPage\b",
        RegexOptions.Compiled);

    private static readonly HashSet<string> KnownAbstractExternalTypes = new(StringComparer.Ordinal)
    {
        "System.Attribute",
        "System.ValueType",
        "System.Enum",
        "System.Delegate",
        "System.MulticastDelegate",
        "System.Array",
        "System.MarshalByRefObject",
        "System.IO.Stream",
        "System.ComponentModel.MemberDescriptor",
        "Microsoft.Maui.Graphics.Paint",
        "Microsoft.Maui.Controls.Internals.Effect"
    };

    private static readonly Dictionary<string, string> KnownExternalBaseTypes = new(StringComparer.Ordinal)
    {
        ["System.Attribute"] = "System.Object",
        ["System.ValueType"] = "System.Object",
        ["System.Enum"] = "System.ValueType",
        ["System.EventArgs"] = "System.Object",
        ["System.Delegate"] = "System.Object",
        ["System.MulticastDelegate"] = "System.Delegate",
        ["System.Exception"] = "System.Object",
        ["System.SystemException"] = "System.Exception",
        ["System.MarshalByRefObject"] = "System.Object",
        ["System.Collections.ObjectModel.Collection`1"] = "System.Object",
        ["System.Collections.ObjectModel.ObservableCollection`1"] = "System.Collections.ObjectModel.Collection`1",
        ["System.Collections.ObjectModel.ReadOnlyCollection`1"] = "System.Object",
        ["System.Collections.Generic.List`1"] = "System.Object",
        ["System.ComponentModel.TypeConverter"] = "System.Object",
        ["Microsoft.Maui.Animations.Animation"] = "System.Object"
    };

    public static MauiCodeOnlyClassHierarchyInfo? TryDetect(string rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory) || !Directory.Exists(rootDirectory))
            return null;

        foreach (var csFile in Directory.EnumerateFiles(rootDirectory, "*.cs", SearchOption.AllDirectories))
        {
            if (IsIgnoredPath(csFile))
                continue;

            // Only handle code-only pages (no sibling .xaml file).
            if (File.Exists(Path.ChangeExtension(csFile, ".xaml")) ||
                csFile.EndsWith(".xaml.cs", StringComparison.OrdinalIgnoreCase))
                continue;

            string code;
            try { code = File.ReadAllText(csFile); }
            catch { continue; }

            var clsMatch = ContentPageClassRegex.Match(code);
            if (!clsMatch.Success)
                continue;

            var looksLikeHierarchy =
                code.Contains("ExportedTypes", StringComparison.Ordinal) &&
                (code.Contains("ClassAndSubclasses", StringComparison.Ordinal) ||
                 code.Contains("AddItemToStackLayout", StringComparison.Ordinal) ||
                 code.Contains("IsDerivedDirectlyFrom", StringComparison.Ordinal) ||
                 code.Contains("Class hierarchy", StringComparison.OrdinalIgnoreCase));

            if (!looksLikeHierarchy)
                continue;

            var info = new MauiCodeOnlyClassHierarchyInfo
            {
                SourceFile = Path.GetRelativePath(rootDirectory, csFile),
                PageClassName = clsMatch.Groups["name"].Value
            };

            ExtractHeaderStrings(code, info);

            var assemblyPath = FindMauiControlsAssembly(rootDirectory);
            info.AssemblyPath = assemblyPath;
            var entries = assemblyPath is not null
                ? TryExtractFromAssembly(assemblyPath)
                : null;

            info.Entries.AddRange(entries is { Count: > 0 } ? entries : BuildFallbackEntries());
            return info;
        }

        return null;
    }

    private static void ExtractHeaderStrings(string code, MauiCodeOnlyClassHierarchyInfo info)
    {
        var eyebrow = MatchLiteralAfter(code, "Style = AppResources.Style(\"Eyebrow\")");
        if (!string.IsNullOrWhiteSpace(eyebrow))
            info.Eyebrow = eyebrow.ToUpperInvariant();

        var title = MatchLiteralAfter(code, "Style = AppResources.Style(\"Title1\")");
        if (!string.IsNullOrWhiteSpace(title))
            info.Title = title;

        var lead = MatchLiteralAfter(code, "Style = AppResources.Style(\"Lead\")");
        if (!string.IsNullOrWhiteSpace(lead))
            info.Lead = lead;
    }

    private static string? MatchLiteralAfter(string code, string styleMarker)
    {
        var idx = code.IndexOf(styleMarker, StringComparison.Ordinal);
        if (idx < 0) return null;
        var windowStart = Math.Max(0, idx - 320);
        var window = code[windowStart..idx];
        var matches = Regex.Matches(window, @"Text\s*=\s*""([^""]+)""");
        return matches.Count > 0 ? matches[^1].Groups[1].Value : null;
    }

    private static bool IsIgnoredPath(string filePath)
    {
        var norm = filePath.Replace('\\', '/');
        return norm.Contains("/bin/", StringComparison.OrdinalIgnoreCase)
               || norm.Contains("/obj/", StringComparison.OrdinalIgnoreCase)
               || norm.Contains("/.git/", StringComparison.OrdinalIgnoreCase)
               || norm.Contains("/Platforms/", StringComparison.OrdinalIgnoreCase)
               || norm.Contains("-TalkDSL/", StringComparison.OrdinalIgnoreCase)
               || norm.Contains("/Generated/", StringComparison.OrdinalIgnoreCase);
    }

    private static string? FindMauiControlsAssembly(string rootDirectory)
    {
        // 1. Prefer an assembly built inside the project's own bin/ or obj/ if present.
        try
        {
            var local = Directory.EnumerateFiles(rootDirectory, "Microsoft.Maui.Controls.dll", SearchOption.AllDirectories)
                .OrderByDescending(ScoreAssemblyPath)
                .FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(local))
                return local;
        }
        catch { /* ignore inaccessible dirs */ }

        // 2. Check the user's NuGet global packages cache.
        var nugetRoot = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        if (string.IsNullOrWhiteSpace(nugetRoot))
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            nugetRoot = Path.Combine(home, ".nuget", "packages");
        }

        var coreDir = Path.Combine(nugetRoot, "microsoft.maui.controls.core");
        if (!Directory.Exists(coreDir))
            return null;

        try
        {
            return Directory.EnumerateFiles(coreDir, "Microsoft.Maui.Controls.dll", SearchOption.AllDirectories)
                .OrderByDescending(ScoreAssemblyPath)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    private static (int Major, int Minor, int Patch, int TfmRank) ScoreAssemblyPath(string path)
    {
        var norm = path.Replace('\\', '/');
        var verMatch = Regex.Match(norm, @"microsoft\.maui\.controls\.core/(\d+)\.(\d+)\.(\d+)");
        var major = verMatch.Success ? int.Parse(verMatch.Groups[1].Value) : 0;
        var minor = verMatch.Success ? int.Parse(verMatch.Groups[2].Value) : 0;
        var patch = verMatch.Success ? int.Parse(verMatch.Groups[3].Value) : 0;

        var tfmRank = norm switch
        {
            _ when norm.Contains("/net11.0-maccatalyst", StringComparison.OrdinalIgnoreCase) => 95,
            _ when norm.Contains("/net11.0-ios", StringComparison.OrdinalIgnoreCase) => 94,
            _ when norm.Contains("/net11.0/", StringComparison.OrdinalIgnoreCase) => 93,
            _ when norm.Contains("/net10.0-maccatalyst", StringComparison.OrdinalIgnoreCase) => 87,
            _ when norm.Contains("/net10.0-ios", StringComparison.OrdinalIgnoreCase) => 86,
            _ when norm.Contains("/net10.0/", StringComparison.OrdinalIgnoreCase) => 85,
            _ when norm.Contains("/net9.0-maccatalyst", StringComparison.OrdinalIgnoreCase) => 80,
            _ when norm.Contains("/net9.0-ios", StringComparison.OrdinalIgnoreCase) => 79,
            _ when norm.Contains("/net9.0/", StringComparison.OrdinalIgnoreCase) => 78,
            _ when norm.Contains("/netstandard2.1/", StringComparison.OrdinalIgnoreCase) => 70,
            _ when norm.Contains("/netstandard2.0/", StringComparison.OrdinalIgnoreCase) => 60,
            _ => 50
        };
        return (major, minor, patch, tfmRank);
    }

    private sealed class TypeNode
    {
        public string FullKey { get; init; } = string.Empty;
        public string SimpleName { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
        public string? BaseKey { get; set; }
        public bool IsAbstract { get; init; }
        public bool InMauiAssembly { get; init; }
        public List<TypeNode> Subclasses { get; } = new();
    }

    /// <summary>
    /// Mirrors <c>ClassHierarchyPage.cs</c> using <see cref="PEReader"/> metadata inspection.
    /// </summary>
    internal static List<MauiHierarchyEntry>? TryExtractFromAssembly(string assemblyPath)
    {
        try
        {
            using var stream = File.OpenRead(assemblyPath);
            using var peReader = new PEReader(stream);
            if (!peReader.HasMetadata)
                return null;
            var reader = peReader.GetMetadataReader();

            var byKey = new Dictionary<string, TypeNode>(StringComparer.Ordinal);
            var seenDisplay = new HashSet<string>(StringComparer.Ordinal);
            var list = new List<TypeNode>();

            void AddNode(TypeNode node)
            {
                if (byKey.ContainsKey(node.FullKey)) return;
                if (!seenDisplay.Add(node.DisplayName)) return;
                byKey[node.FullKey] = node;
                list.Add(node);
            }

            foreach (var handle in reader.TypeDefinitions)
            {
                var td = reader.GetTypeDefinition(handle);
                var rawName = reader.GetString(td.Name);
                if (rawName == "<Module>") continue;

                // Public top-level types only, exclude interfaces (matches ClassHierarchyPage.cs).
                var vis = td.Attributes & TypeAttributes.VisibilityMask;
                if (vis != TypeAttributes.Public) continue;
                if ((td.Attributes & TypeAttributes.Interface) != 0) continue;

                var ns = reader.GetString(td.Namespace);
                var fullKey = string.IsNullOrEmpty(ns) ? rawName : $"{ns}.{rawName}";
                var genericParams = td.GetGenericParameters()
                    .Select(gp => reader.GetString(reader.GetGenericParameter(gp).Name))
                    .ToList();
                var displayName = FormatDisplayName(rawName, ns, inMauiAssembly: true, genericParams);
                var baseKey = ResolveBaseTypeKey(reader, td.BaseType);
                var isAbstract = (td.Attributes & TypeAttributes.Abstract) != 0;

                AddNode(new TypeNode
                {
                    FullKey = fullKey,
                    SimpleName = rawName,
                    DisplayName = displayName,
                    BaseKey = baseKey,
                    IsAbstract = isAbstract,
                    InMauiAssembly = true
                });
            }

            // Ensure every class's base type (up to System.Object) is present.
            for (var i = 0; i < list.Count; i++)
            {
                var child = list[i];
                var baseKey = child.BaseKey;
                if (string.IsNullOrEmpty(baseKey) || baseKey == "System.Object")
                    continue;
                if (byKey.ContainsKey(baseKey))
                    continue;

                var lastDot = baseKey.LastIndexOf('.');
                var ns = lastDot > 0 ? baseKey[..lastDot] : "";
                var simple = lastDot > 0 ? baseKey[(lastDot + 1)..] : baseKey;
                var parentBase = KnownExternalBaseTypes.TryGetValue(baseKey, out var kb)
                    ? kb
                    : "System.Object";

                AddNode(new TypeNode
                {
                    FullKey = baseKey,
                    SimpleName = simple,
                    DisplayName = FormatDisplayName(simple, ns, inMauiAssembly: false, genericParams: null),
                    BaseKey = parentBase,
                    IsAbstract = KnownAbstractExternalTypes.Contains(baseKey),
                    InMauiAssembly = false
                });
            }

            // Sort by simple type name (matches ClassHierarchyPage.cs: string.Compare(t1.Type.Name, t2.Type.Name)).
            list.Sort((a, b) =>
            {
                var cmp = StringComparer.OrdinalIgnoreCase.Compare(a.SimpleName, b.SimpleName);
                return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.SimpleName, b.SimpleName);
            });

            var root = new TypeNode
            {
                FullKey = "System.Object",
                SimpleName = "Object",
                DisplayName = "System.Object",
                BaseKey = null,
                IsAbstract = false,
                InMauiAssembly = false
            };

            // Attach each node directly under its base class (fallback to root if orphaned).
            var childrenByBase = new Dictionary<string, List<TypeNode>>(StringComparer.Ordinal);
            foreach (var node in list)
            {
                var parentKey = string.IsNullOrEmpty(node.BaseKey) ||
                                (node.BaseKey != "System.Object" && !byKey.ContainsKey(node.BaseKey))
                    ? "System.Object"
                    : node.BaseKey;
                if (!childrenByBase.TryGetValue(parentKey, out var bucket))
                {
                    bucket = new List<TypeNode>();
                    childrenByBase[parentKey] = bucket;
                }
                bucket.Add(node);
            }

            var output = new List<MauiHierarchyEntry>(list.Count + 1);
            var visited = new HashSet<string>(StringComparer.Ordinal);

            void Walk(TypeNode current, int level)
            {
                if (!visited.Add(current.FullKey)) return;
                output.Add(new MauiHierarchyEntry(current.DisplayName, level, current.IsAbstract));
                if (childrenByBase.TryGetValue(current.FullKey, out var kids))
                {
                    foreach (var kid in kids)
                        Walk(kid, level + 1);
                }
            }

            Walk(root, 0);
            return output;
        }
        catch
        {
            return null;
        }
    }

    private static string? ResolveBaseTypeKey(MetadataReader reader, EntityHandle baseHandle)
    {
        if (baseHandle.IsNil)
            return null;

        switch (baseHandle.Kind)
        {
            case HandleKind.TypeDefinition:
            {
                var td = reader.GetTypeDefinition((TypeDefinitionHandle)baseHandle);
                var ns = reader.GetString(td.Namespace);
                var name = reader.GetString(td.Name);
                return string.IsNullOrEmpty(ns) ? name : $"{ns}.{name}";
            }
            case HandleKind.TypeReference:
            {
                var tr = reader.GetTypeReference((TypeReferenceHandle)baseHandle);
                var ns = reader.GetString(tr.Namespace);
                var name = reader.GetString(tr.Name);
                return string.IsNullOrEmpty(ns) ? name : $"{ns}.{name}";
            }
            case HandleKind.TypeSpecification:
            {
                // Generic base type (e.g. BaseClass<T>): decode the leading GenericInst type def/ref token.
                var ts = reader.GetTypeSpecification((TypeSpecificationHandle)baseHandle);
                var sig = reader.GetBlobReader(ts.Signature);
                var header = sig.ReadSignatureTypeCode();
                if (header == SignatureTypeCode.GenericTypeInstance)
                {
                    _ = sig.ReadSignatureTypeCode(); // Class or ValueType
                    var genericDefHandle = sig.ReadTypeHandle();
                    return ResolveBaseTypeKey(reader, genericDefHandle);
                }
                return null;
            }
            default:
                return null;
        }
    }

    private static string FormatDisplayName(
        string rawName,
        string ns,
        bool inMauiAssembly,
        List<string>? genericParams)
    {
        var baseName = inMauiAssembly || string.IsNullOrEmpty(ns)
            ? rawName
            : $"{ns}.{rawName}";

        var tick = baseName.IndexOf('`');
        if (tick < 0)
            return baseName;

        var arityStr = baseName[(tick + 1)..];
        var stem = baseName[..tick];
        if (genericParams is { Count: > 0 })
            return $"{stem}<{string.Join(", ", genericParams)}>";

        if (int.TryParse(arityStr, out var arity) && arity > 0)
        {
            var placeholders = arity == 1
                ? "T"
                : string.Join(", ", Enumerable.Range(1, arity).Select(i => $"T{i}"));
            return $"{stem}<{placeholders}>";
        }

        return stem;
    }

    /// <summary>
    /// Deterministic fallback hierarchy used when <c>Microsoft.Maui.Controls.dll</c> is not present
    /// in the local NuGet cache (e.g., isolated CI environments).
    /// </summary>
    internal static List<MauiHierarchyEntry> BuildFallbackEntries() => new()
    {
        new("System.Object", 0, false),
        new("AccessibilityExtensions", 1, true),
        new("Microsoft.Maui.Animations.Animation", 1, false),
        new("Animation", 2, false),
        new("AnimationExtensions", 1, true),
        new("System.Attribute", 1, true),
        new("ContentPropertyAttribute", 2, false),
        new("ExportFontAttribute", 2, false),
        new("BindableObject", 1, true),
        new("Behavior", 2, true),
        new("BindableProperty", 1, false),
        new("Brush", 2, true),
        new("SolidColorBrush", 3, false),
        new("Element", 2, true),
        new("NavigableElement", 3, false),
        new("VisualElement", 4, false),
        new("Page", 5, false),
        new("ContentPage", 6, false),
        new("FlyoutPage", 6, false),
        new("NavigationPage", 6, false),
        new("Shell", 6, false),
        new("TabbedPage", 6, false),
        new("View", 5, false),
        new("ActivityIndicator", 6, false),
        new("Border", 6, false),
        new("BoxView", 6, false),
        new("Button", 6, false),
        new("CheckBox", 6, false),
        new("ContentView", 6, false),
        new("DatePicker", 6, false),
        new("Image", 6, false),
        new("InputView", 6, false),
        new("Editor", 7, false),
        new("Entry", 7, false),
        new("SearchBar", 7, false),
        new("ItemsView", 6, false),
        new("StructuredItemsView", 7, false),
        new("SelectableItemsView", 8, false),
        new("CollectionView", 9, false),
        new("Label", 6, false),
        new("Layout", 6, true),
        new("FlexLayout", 7, false),
        new("Grid", 7, false),
        new("StackBase", 7, true),
        new("HorizontalStackLayout", 8, false),
        new("StackLayout", 8, false),
        new("VerticalStackLayout", 8, false),
        new("Picker", 6, false),
        new("ProgressBar", 6, false),
        new("RadioButton", 6, false),
        new("ScrollView", 6, false),
        new("Slider", 6, false),
        new("Stepper", 6, false),
        new("Switch", 6, false),
        new("TimePicker", 6, false),
        new("WebView", 6, false),
        new("ImageSource", 2, true),
        new("FileImageSource", 3, false),
        new("FontImageSource", 3, false),
        new("StreamImageSource", 3, false),
        new("UriImageSource", 3, false),
        new("System.ValueType", 1, true),
        new("System.Enum", 2, true)
    };
}
