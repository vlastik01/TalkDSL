using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace St2Native.Core.Migration.Xamarin;

/// <summary>What the rewriter learned about one C# file while converting it.</summary>
public sealed class XamarinCSharpFileReport
{
    public string? NewText { get; set; }
    /// <summary>Renderer / effect that cannot be ported automatically (excluded from the build).</summary>
    public bool IsRendererOrEffect { get; set; }

    /// <summary>Renderer kept as a MAUI compatibility renderer; register these in <c>ConfigureMauiHandlers</c>.</summary>
    public List<(string View, string Renderer)> HandlerRegistrations { get; } = new();
    public bool IsAndroidActivity { get; set; }
    public bool IsIosAppDelegate { get; set; }
    public bool DeclaresAndroidApplication { get; set; }
    /// <summary>The Android <c>[Application]</c> class was rebased onto <c>MauiApplication</c>.</summary>
    public bool IsAndroidMauiApplication { get; set; }
    public string? Namespace { get; set; }
    public List<string> DependencyImplementations { get; } = new();
    public List<(string Message, int Line)> ObsoleteApis { get; } = new();
    public List<(string Message, int Line)> Gaps { get; } = new();
    public bool UsesDependencyServiceGet { get; set; }
}

public sealed record XamarinCSharpContext(
    XamarinProjectKind ProjectKind,
    string RootNamespace,
    IReadOnlyDictionary<string, string> DeclaredTypes,
    string? CreateMauiAppCall = null);

/// <summary>
/// Minimal-diff Xamarin.Forms → MAUI C# rewrite. Only spans that MAUI requires are edited; comments,
/// blank lines and formatting are kept. Returns <see cref="XamarinCSharpFileReport.NewText"/> = null
/// when nothing changes, so the caller can copy the file byte-for-byte.
/// </summary>
public static class XamarinCSharpRewriter
{
    /// <summary>Android Support → AndroidX namespaces whose packages MAUI already references.</summary>
    private static readonly Dictionary<string, string> AndroidSupportNamespaces = new(StringComparer.Ordinal)
    {
        ["Android.Support.V7.App"] = "AndroidX.AppCompat.App",
        ["Android.Support.V7.Widget"] = "AndroidX.AppCompat.Widget",
        ["Android.Support.V4.App"] = "AndroidX.Core.App",
        ["Android.Support.V4.Content"] = "AndroidX.Core.Content",
        ["Android.Support.V4.View"] = "AndroidX.Core.View",
        ["Android.Support.V4.Widget"] = "AndroidX.Core.Widget",
    };

    private static readonly Dictionary<string, string> EssentialsNamespaces = new(StringComparer.Ordinal)
    {
        ["Platform"] = "Microsoft.Maui.ApplicationModel",
        ["MainThread"] = "Microsoft.Maui.ApplicationModel",
        ["AppInfo"] = "Microsoft.Maui.ApplicationModel",
        ["AppActions"] = "Microsoft.Maui.ApplicationModel",
        ["Browser"] = "Microsoft.Maui.ApplicationModel",
        ["Launcher"] = "Microsoft.Maui.ApplicationModel",
        ["Map"] = "Microsoft.Maui.ApplicationModel",
        ["Permissions"] = "Microsoft.Maui.ApplicationModel",
        ["VersionTracking"] = "Microsoft.Maui.ApplicationModel",
        ["Preferences"] = "Microsoft.Maui.Storage",
        ["SecureStorage"] = "Microsoft.Maui.Storage",
        ["FileSystem"] = "Microsoft.Maui.Storage",
        ["FilePicker"] = "Microsoft.Maui.Storage",
        ["DeviceInfo"] = "Microsoft.Maui.Devices",
        ["DeviceDisplay"] = "Microsoft.Maui.Devices",
        ["DevicePlatform"] = "Microsoft.Maui.Devices",
        ["DeviceIdiom"] = "Microsoft.Maui.Devices",
        ["Battery"] = "Microsoft.Maui.Devices",
        ["Flashlight"] = "Microsoft.Maui.Devices",
        ["HapticFeedback"] = "Microsoft.Maui.Devices",
        ["Vibration"] = "Microsoft.Maui.Devices",
        ["Geolocation"] = "Microsoft.Maui.Devices.Sensors",
        ["Geocoding"] = "Microsoft.Maui.Devices.Sensors",
        ["Location"] = "Microsoft.Maui.Devices.Sensors",
        ["Accelerometer"] = "Microsoft.Maui.Devices.Sensors",
        ["Compass"] = "Microsoft.Maui.Devices.Sensors",
        ["Gyroscope"] = "Microsoft.Maui.Devices.Sensors",
        ["Connectivity"] = "Microsoft.Maui.Networking",
        ["NetworkAccess"] = "Microsoft.Maui.Networking",
        ["Email"] = "Microsoft.Maui.ApplicationModel.Communication",
        ["Sms"] = "Microsoft.Maui.ApplicationModel.Communication",
        ["PhoneDialer"] = "Microsoft.Maui.ApplicationModel.Communication",
        ["Contacts"] = "Microsoft.Maui.ApplicationModel.Communication",
        ["Clipboard"] = "Microsoft.Maui.ApplicationModel.DataTransfer",
        ["Share"] = "Microsoft.Maui.ApplicationModel.DataTransfer",
        ["MediaPicker"] = "Microsoft.Maui.Media",
        ["Screenshot"] = "Microsoft.Maui.Media",
        ["TextToSpeech"] = "Microsoft.Maui.Media",
        ["WebAuthenticator"] = "Microsoft.Maui.Authentication",
    };

    private static readonly HashSet<string> GraphicsTypes = new(StringComparer.Ordinal)
    {
        "Color", "Colors", "Point", "Size", "Rect", "PointF", "SizeF", "RectF"
    };

    private static readonly HashSet<string> MauiCoreTypes = new(StringComparer.Ordinal)
    {
        "Thickness", "CornerRadius", "Easing", "Keyboard", "TextAlignment", "LineBreakMode", "FontAttributes"
    };

    private static readonly HashSet<string> NamedColors = new(StringComparer.Ordinal)
    {
        "AliceBlue", "AntiqueWhite", "Aqua", "Aquamarine", "Azure", "Beige", "Bisque", "Black", "BlanchedAlmond", "Blue",
        "BlueViolet", "Brown", "BurlyWood", "CadetBlue", "Chartreuse", "Chocolate", "Coral", "CornflowerBlue", "Cornsilk",
        "Crimson", "Cyan", "DarkBlue", "DarkCyan", "DarkGoldenrod", "DarkGray", "DarkGreen", "DarkKhaki", "DarkMagenta",
        "DarkOliveGreen", "DarkOrange", "DarkOrchid", "DarkRed", "DarkSalmon", "DarkSeaGreen", "DarkSlateBlue",
        "DarkSlateGray", "DarkTurquoise", "DarkViolet", "DeepPink", "DeepSkyBlue", "DimGray", "DodgerBlue", "Firebrick",
        "FloralWhite", "ForestGreen", "Fuchsia", "Gainsboro", "GhostWhite", "Gold", "Goldenrod", "Gray", "Green",
        "GreenYellow", "Honeydew", "HotPink", "IndianRed", "Indigo", "Ivory", "Khaki", "Lavender", "LavenderBlush",
        "LawnGreen", "LemonChiffon", "LightBlue", "LightCoral", "LightCyan", "LightGoldenrodYellow", "LightGray",
        "LightGreen", "LightPink", "LightSalmon", "LightSeaGreen", "LightSkyBlue", "LightSlateGray", "LightSteelBlue",
        "LightYellow", "Lime", "LimeGreen", "Linen", "Magenta", "Maroon", "MediumAquamarine", "MediumBlue",
        "MediumOrchid", "MediumPurple", "MediumSeaGreen", "MediumSlateBlue", "MediumSpringGreen", "MediumTurquoise",
        "MediumVioletRed", "MidnightBlue", "MintCream", "MistyRose", "Moccasin", "NavajoWhite", "Navy", "OldLace",
        "Olive", "OliveDrab", "Orange", "OrangeRed", "Orchid", "PaleGoldenrod", "PaleGreen", "PaleTurquoise",
        "PaleVioletRed", "PapayaWhip", "PeachPuff", "Peru", "Pink", "Plum", "PowderBlue", "Purple", "Red", "RosyBrown",
        "RoyalBlue", "SaddleBrown", "Salmon", "SandyBrown", "SeaGreen", "SeaShell", "Sienna", "Silver", "SkyBlue",
        "SlateBlue", "SlateGray", "Snow", "SpringGreen", "SteelBlue", "Tan", "Teal", "Thistle", "Tomato", "Transparent",
        "Turquoise", "Violet", "Wheat", "White", "WhiteSmoke", "Yellow", "YellowGreen"
    };

    private static readonly string[] RendererBaseSuffixes = ["Renderer", "PlatformEffect", "ViewRenderer"];

    /// <summary>Renderer base classes that still ship in <c>Microsoft.Maui.Controls.Handlers.Compatibility</c> (MAUI 11).</summary>
    private static readonly string[] CompatibilityRendererBases = ["VisualElementRenderer", "ViewRenderer"];

    private static readonly string[] IosOnlyCompatibilityRendererBases = ["PageRenderer", "TabbedRenderer", "NavigationRenderer"];

    private static readonly string[] CompatibilityNamespaces =
        ["Microsoft.Maui.Controls.Handlers.Compatibility", "Microsoft.Maui.Controls.Platform"];

    public static XamarinCSharpFileReport Rewrite(string text, XamarinCSharpContext context)
    {
        var report = new XamarinCSharpFileReport();
        var tree = CSharpSyntaxTree.ParseText(text);
        var root = tree.GetCompilationUnitRoot();
        var source = SourceText.From(text);

        report.Namespace = root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString();
        DetectRenderersAndAttributes(root, context, report);
        var exportRenderers = report.IsRendererOrEffect ? PortableExportRenderers(root, context) : null;
        if (report.IsRendererOrEffect && exportRenderers is null)
            return report;
        report.IsRendererOrEffect = false;

        var hadForms = root.Usings.Any(u => u.Name?.ToString() is { } n && (n == "Xamarin.Forms" || n.StartsWith("Xamarin.Forms.", StringComparison.Ordinal)))
                       || text.Contains("Xamarin.Forms.", StringComparison.Ordinal);
        var identifiers = root.DescendantTokens()
            .Where(t => t.IsKind(SyntaxKind.IdentifierToken))
            .Select(t => t.ValueText)
            .ToHashSet(StringComparer.Ordinal);

        var changes = new List<TextChange>();
        var required = new SortedSet<string>(StringComparer.Ordinal);

        RewriteBaseTypes(root, context, report, changes, required);
        RemoveFormsStartupStatements(root, source, report, changes);
        RewriteUsings(root, source, identifiers, changes, renderer: exportRenderers is not null);
        foreach (var (attributeList, view, renderer) in exportRenderers ?? [])
        {
            changes.Add(RemoveWholeLine(source, attributeList));
            report.HandlerRegistrations.Add((QualifyDeclared(view, root, context), QualifyDeclared(renderer, root, context)));
        }
        RewriteQualifiedPrefixes(root, changes);
        if (hadForms)
            QualifyPlatformConfigurationMarkers(root, changes);
        RewriteColors(root, report, changes, required, hadForms);
        CollectGapsAndObsoleteApis(root, report);

        if (hadForms)
        {
            if (identifiers.Overlaps(GraphicsTypes))
                required.Add("Microsoft.Maui.Graphics");
            if (identifiers.Overlaps(MauiCoreTypes))
                required.Add("Microsoft.Maui");
        }

        if (report.IsIosAppDelegate || report.IsAndroidMauiApplication)
        {
            required.Add("Microsoft.Maui");
            required.Add("Microsoft.Maui.Hosting");
            if (context.CreateMauiAppCall?.Contains(".Services.", StringComparison.Ordinal) == true)
                required.Add("Microsoft.Extensions.DependencyInjection");
            InsertCreateMauiApp(root, source, context, changes);
        }

        AddMissingUsings(root, source, required, changes);

        if (changes.Count == 0)
            return report;

        changes = RemoveOverlaps(changes);
        report.NewText = source.WithChanges(changes).ToString();
        return report;
    }

    /// <summary>Simple type name → fully qualified name for every type declared in the given sources.</summary>
    public static Dictionary<string, string> CollectDeclaredTypes(IEnumerable<string> sources)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var ambiguous = new HashSet<string>(StringComparer.Ordinal);
        foreach (var text in sources)
        {
            var root = CSharpSyntaxTree.ParseText(text).GetCompilationUnitRoot();
            foreach (var type in root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
            {
                var ns = type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString();
                var outer = string.Join(".", type.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(t => t.Identifier.ValueText));
                var name = type.Identifier.ValueText;
                var full = string.Join(".", new[] { ns, outer, name }.Where(s => !string.IsNullOrEmpty(s)));
                if (map.TryGetValue(name, out var existing) && existing != full)
                    ambiguous.Add(name);
                else
                    map[name] = full;
            }
        }

        foreach (var name in ambiguous)
            map.Remove(name);
        return map;
    }

    private static void DetectRenderersAndAttributes(CompilationUnitSyntax root, XamarinCSharpContext context, XamarinCSharpFileReport report)
    {
        foreach (var list in root.AttributeLists.Where(a => a.Target?.Identifier.ValueText == "assembly"))
        {
            foreach (var attr in list.Attributes)
            {
                var name = LastIdentifier(attr.Name);
                if (name is "ExportRenderer" or "ExportRendererAttribute" or "ExportEffect" or "ExportEffectAttribute"
                    or "ExportImageSourceHandler" or "ExportCell")
                {
                    report.IsRendererOrEffect = true;
                }
                else if (name is "Dependency" or "DependencyAttribute"
                         && attr.ArgumentList?.Arguments.FirstOrDefault()?.Expression is TypeOfExpressionSyntax typeOf)
                {
                    var simple = LastIdentifier(typeOf.Type);
                    report.DependencyImplementations.Add(
                        (typeOf.Type is SimpleNameSyntax ? LocalTypeName(root, simple) : null)
                        ?? (context.DeclaredTypes.TryGetValue(simple, out var full) ? full : typeOf.Type.ToString()));
                }
            }
        }

        if (context.ProjectKind is XamarinProjectKind.Android or XamarinProjectKind.iOS)
        {
            foreach (var cls in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                var bases = cls.BaseList?.Types.Select(t => LastIdentifier(t.Type)) ?? [];
                if (bases.Any(b => RendererBaseSuffixes.Any(s => b.EndsWith(s, StringComparison.Ordinal))))
                    report.IsRendererOrEffect = true;
                if (cls.AttributeLists.SelectMany(a => a.Attributes).Any(a => LastIdentifier(a.Name) is "Application" or "ApplicationAttribute"))
                    report.DeclaresAndroidApplication = true;
            }
        }
    }

    /// <summary>
    /// The file's <c>[assembly: ExportRenderer]</c> lists when every renderer in it derives from a base class MAUI 11 still ships
    /// (and it exports nothing else); otherwise null, and the file is excluded from the build.
    /// </summary>
    private static List<(AttributeListSyntax List, string View, string Renderer)>? PortableExportRenderers(CompilationUnitSyntax root, XamarinCSharpContext context)
    {
        if (context.ProjectKind is not (XamarinProjectKind.Android or XamarinProjectKind.iOS))
            return null;
        var portableBases = context.ProjectKind == XamarinProjectKind.iOS
            ? [.. CompatibilityRendererBases, .. IosOnlyCompatibilityRendererBases]
            : CompatibilityRendererBases;

        var exports = new List<(AttributeListSyntax, string, string)>();
        foreach (var list in root.AttributeLists.Where(a => a.Target?.Identifier.ValueText == "assembly"))
        {
            var names = list.Attributes.Select(a => LastIdentifier(a.Name)).ToList();
            if (names.Any(n => n.StartsWith("Export", StringComparison.Ordinal) && n is not ("ExportRenderer" or "ExportRendererAttribute")))
                return null;
            if (!names.Any(n => n is "ExportRenderer" or "ExportRendererAttribute"))
                continue;
            if (list.Attributes.Count != 1 || list.Attributes[0].ArgumentList?.Arguments is not { Count: 2 } args
                || args[0].Expression is not TypeOfExpressionSyntax view || args[1].Expression is not TypeOfExpressionSyntax renderer)
                return null;
            exports.Add((list, view.Type.ToString(), renderer.Type.ToString()));
        }

        foreach (var cls in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            var bases = cls.BaseList?.Types.Select(t => LastIdentifier(t.Type)).ToList() ?? [];
            if (bases.Any(b => RendererBaseSuffixes.Any(s => b.EndsWith(s, StringComparison.Ordinal)) && !portableBases.Contains(b)))
                return null;
        }

        return exports;
    }

    /// <summary><c>global::</c>-qualified name when the type is declared in this file or the app; otherwise as written.</summary>
    private static string QualifyDeclared(string type, CompilationUnitSyntax root, XamarinCSharpContext context)
    {
        var simple = type.Split('.')[^1];
        if (LocalTypeName(root, simple) is { } local)
            return "global::" + local;
        return context.DeclaredTypes.TryGetValue(simple, out var full) ? "global::" + full : type;
    }

    /// <summary>Namespace-qualified name of a class declared in this file (also when another project declares the same name).</summary>
    private static string? LocalTypeName(CompilationUnitSyntax root, string simple)
    {
        var local = root.DescendantNodes().OfType<ClassDeclarationSyntax>().FirstOrDefault(c => c.Identifier.ValueText == simple);
        if (local is null)
            return null;
        var ns = local.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString();
        return ns is null ? simple : $"{ns}.{simple}";
    }

    private static void RewriteBaseTypes(
        CompilationUnitSyntax root, XamarinCSharpContext context, XamarinCSharpFileReport report, List<TextChange> changes, SortedSet<string> required)
    {
        foreach (var baseType in root.DescendantNodes().OfType<SimpleBaseTypeSyntax>())
        {
            var name = LastIdentifier(baseType.Type);
            string? replacement = name switch
            {
                "FormsAppCompatActivity" or "FormsApplicationActivity" => "MauiAppCompatActivity",
                "FormsApplicationDelegate" => "MauiUIApplicationDelegate",
                "Application" when context.ProjectKind == XamarinProjectKind.Android && IsAndroidApplicationClass(baseType) => "MauiApplication",
                _ => null
            };
            if (replacement is null)
                continue;

            changes.Add(new TextChange(baseType.Type.Span, replacement));
            required.Add("Microsoft.Maui");
            if (replacement == "MauiAppCompatActivity")
                report.IsAndroidActivity = true;
            else if (replacement == "MauiApplication")
                report.IsAndroidMauiApplication = true;
            else
                report.IsIosAppDelegate = true;
        }
    }

    /// <summary>The base type belongs to a class marked <c>[Application]</c> (Android.App.Application, which MAUI replaces).</summary>
    private static bool IsAndroidApplicationClass(SimpleBaseTypeSyntax baseType) =>
        baseType.Parent?.Parent is ClassDeclarationSyntax cls
        && cls.BaseList!.Types.First() == baseType
        && cls.AttributeLists.SelectMany(a => a.Attributes).Any(a => LastIdentifier(a.Name) is "Application" or "ApplicationAttribute");

    private static void RemoveFormsStartupStatements(CompilationUnitSyntax root, SourceText source, XamarinCSharpFileReport report, List<TextChange> changes)
    {
        foreach (var statement in root.DescendantNodes().OfType<ExpressionStatementSyntax>())
        {
            var remove = false;
            switch (statement.Expression)
            {
                case InvocationExpressionSyntax invocation:
                {
                    var callee = invocation.Expression.ToString();
                    if (callee.EndsWith("Forms.Init", StringComparison.Ordinal) || callee.EndsWith("Forms.SetFlags", StringComparison.Ordinal)
                        || callee.EndsWith("Calabash.Start", StringComparison.Ordinal))
                        remove = true;
                    else if (callee == "LoadApplication" || callee == "base.LoadApplication")
                    {
                        remove = true;
                        if (invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression is ObjectCreationExpressionSyntax creation
                            && creation.ArgumentList is { Arguments.Count: > 0 })
                        {
                            report.Gaps.Add(($"`{invocation}` passes constructor arguments to `App`. MAUI creates `App` through `UseMauiApp<App>()`; register those dependencies in `MauiProgram` and inject them into `App`.",
                                LineOf(statement)));
                        }
                    }
                    break;
                }
                case AssignmentExpressionSyntax assignment
                    when assignment.Left.ToString() is "TabLayoutResource" or "ToolbarResource":
                    remove = true;
                    break;
            }

            if (remove)
                changes.Add(RemoveWholeLine(source, statement));
        }
    }

    private static void RewriteUsings(CompilationUnitSyntax root, SourceText source, HashSet<string> identifiers, List<TextChange> changes, bool renderer)
    {
        foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
        {
            var name = directive.Name?.ToString();
            if (name is null)
                continue;

            var targets = renderer && name is "Xamarin.Forms.Platform.Android" or "Xamarin.Forms.Platform.iOS"
                ? CompatibilityNamespaces
                : MapNamespace(name, identifiers);
            if (targets is null)
                continue;

            var prefix = directive.Alias is null ? "" : directive.Alias + " ";
            var staticKw = directive.StaticKeyword.IsKind(SyntaxKind.StaticKeyword) ? "static " : "";
            var global = directive.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword) ? "global " : "";
            var indent = IndentOf(source, directive);
            var newline = NewLineOf(source);
            var text = string.Join(newline + indent, targets.Select(t => $"{global}using {staticKw}{prefix}{t};"));
            changes.Add(new TextChange(directive.Span, text));
        }
    }

    private static IReadOnlyList<string>? MapNamespace(string name, HashSet<string> identifiers)
    {
        if (name == "Xamarin.Essentials")
        {
            var needed = identifiers
                .Where(EssentialsNamespaces.ContainsKey)
                .Select(i => EssentialsNamespaces[i])
                .Distinct()
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();
            return needed.Count > 0 ? needed : ["Microsoft.Maui.ApplicationModel"];
        }

        if (AndroidSupportNamespaces.TryGetValue(name, out var androidX))
            return [androidX];
        if (name is "Xamarin.Forms.Platform.Android" or "Xamarin.Forms.Platform.iOS")
            return ["Microsoft.Maui"];
        if (name == "Xamarin.Forms")
            return ["Microsoft.Maui.Controls"];
        if (name.StartsWith("Xamarin.Forms.", StringComparison.Ordinal))
            return ["Microsoft.Maui.Controls." + name["Xamarin.Forms.".Length..]];
        if (name == "Xamarin.CommunityToolkit.Markup" || name.StartsWith("Xamarin.CommunityToolkit.Markup.", StringComparison.Ordinal))
            return ["CommunityToolkit.Maui.Markup" + name["Xamarin.CommunityToolkit.Markup".Length..]];
        return null;
    }

    /// <summary>
    /// <c>On&lt;iOS&gt;()</c> → <c>On&lt;global::Microsoft.Maui.Controls.PlatformConfiguration.iOS&gt;()</c>. In a single project the
    /// heads' namespaces (<c>App.iOS</c>, <c>App.Android</c>) share the app's assembly, and inside <c>namespace App</c> the
    /// bare name binds to that namespace instead of the platform type.
    /// </summary>
    private static void QualifyPlatformConfigurationMarkers(CompilationUnitSyntax root, List<TextChange> changes)
    {
        foreach (var on in root.DescendantNodes().OfType<GenericNameSyntax>())
        {
            if (on.Identifier.ValueText != "On" || on.TypeArgumentList.Arguments is not [IdentifierNameSyntax platform]
                || platform.Identifier.ValueText is not ("iOS" or "Android" or "Windows" or "macOS" or "Tizen"))
                continue;
            changes.Add(new TextChange(platform.Span, "global::Microsoft.Maui.Controls.PlatformConfiguration." + platform.Identifier.ValueText));
        }
    }

    private static void RewriteQualifiedPrefixes(CompilationUnitSyntax root, List<TextChange> changes)
    {
        foreach (var node in root.DescendantNodes())
        {
            if (node.Ancestors().Any(a => a is UsingDirectiveSyntax))
                continue;
            if (node is not (QualifiedNameSyntax or MemberAccessExpressionSyntax or AliasQualifiedNameSyntax))
                continue;

            var text = node.ToString();
            var global = text.StartsWith("global::", StringComparison.Ordinal) ? "global::" : "";
            var bare = text[global.Length..];
            if (bare is not ("Xamarin.Forms" or "Xamarin.Essentials"))
                continue;

            var parent = node.Parent;
            var isPrefix = parent switch
            {
                QualifiedNameSyntax q => q.Left == node,
                MemberAccessExpressionSyntax m => m.Expression == node,
                _ => false
            };
            if (!isPrefix)
                continue;

            string replacement;
            if (bare == "Xamarin.Forms")
            {
                replacement = "Microsoft.Maui.Controls";
            }
            else
            {
                var member = parent switch
                {
                    QualifiedNameSyntax q => q.Right.Identifier.ValueText,
                    MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
                    _ => ""
                };
                replacement = EssentialsNamespaces.TryGetValue(member, out var ns) ? ns : "Microsoft.Maui.ApplicationModel";
            }

            changes.Add(new TextChange(node.Span, global + replacement));
        }
    }

    private static void RewriteColors(CompilationUnitSyntax root, XamarinCSharpFileReport report, List<TextChange> changes, SortedSet<string> required, bool hadForms)
    {
        if (!hadForms)
            return;

        foreach (var access in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            if (access.Expression.ToString() != "Color")
                continue;
            var member = access.Name.Identifier.ValueText;
            if (NamedColors.Contains(member))
            {
                changes.Add(new TextChange(access.Expression.Span, "Colors"));
                required.Add("Microsoft.Maui.Graphics");
            }
            else if (member is "Default" or "Accent")
            {
                report.Gaps.Add(($"`Color.{member}` does not exist in MAUI. Use `null` (platform default) or an explicit color / resource.", LineOf(access)));
            }
        }
    }

    private static void CollectGapsAndObsoleteApis(CompilationUnitSyntax root, XamarinCSharpFileReport report)
    {
        foreach (var access in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            var receiver = access.Expression.ToString();
            var member = access.Name.Identifier.ValueText;
            if (receiver == "Device")
                report.ObsoleteApis.Add(($"`Device.{member}` still compiles in MAUI but is obsolete (MainThread / DeviceInfo / Dispatcher replace it).", LineOf(access)));
            else if (receiver == "MessagingCenter")
                report.ObsoleteApis.Add(("`MessagingCenter` still compiles in MAUI but is obsolete (`WeakReferenceMessenger` replaces it).", LineOf(access)));
            else if (member == "Properties" && receiver.EndsWith("Application.Current", StringComparison.Ordinal))
                report.Gaps.Add(("`Application.Current.Properties` was removed in MAUI. Use `Preferences` (Microsoft.Maui.Storage).", LineOf(access)));
            else if (receiver == "DependencyService" && member.StartsWith("Get", StringComparison.Ordinal))
                report.UsesDependencyServiceGet = true;
            else if (member == "EnableCollectionSynchronization" && receiver.EndsWith("BindingBase", StringComparison.Ordinal))
                report.Gaps.Add(("`BindingBase.EnableCollectionSynchronization` compiles in MAUI, but `CollectionView` ignores it: changing the collection off the UI thread shows duplicate or missing items on iOS. Make the changes on the UI thread (`MainThread.InvokeOnMainThreadAsync`).", LineOf(access)));
            else if (receiver == "LayoutOptions" && member.EndsWith("AndExpand", StringComparison.Ordinal))
                report.ObsoleteApis.Add(($"`LayoutOptions.{member}` still compiles in MAUI but StackLayout expansion is obsolete (use a `Grid`).", LineOf(access)));
        }

        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var name = invocation.Expression switch
            {
                MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
                IdentifierNameSyntax i => i.Identifier.ValueText,
                _ => null
            };
            if (name is not null && ObsoleteAsyncMethods.Contains(name))
                report.ObsoleteApis.Add(($"`{name}` still compiles in MAUI but is obsolete (use `{name}Async`).", LineOf(invocation)));
        }

        foreach (var assignment in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            var target = assignment.Left switch
            {
                IdentifierNameSyntax i => i.Identifier.ValueText,
                MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
                _ => null
            };
            if (target == "MainPage" && IsApplicationMainPage(assignment))
                report.ObsoleteApis.Add(("Setting `Application.MainPage` still compiles in MAUI but is obsolete (override `CreateWindow` and return `new Window(page)`).", LineOf(assignment)));
        }

        foreach (var creation in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
        {
            var type = LastIdentifier(creation.Type);
            if (ObsoleteControls.TryGetValue(type, out var replacement))
                report.ObsoleteApis.Add(($"`{type}` still compiles in MAUI but is obsolete ({replacement}).", LineOf(creation)));
        }

        foreach (var attr in root.DescendantNodes().OfType<AttributeSyntax>())
        {
            var name = LastIdentifier(attr.Name);
            if (name is "XamlCompilation" or "XamlCompilationAttribute")
                report.ObsoleteApis.Add(("`[XamlCompilation]` still compiles in MAUI but is obsolete (XAML is compiled by default; remove the attribute).", LineOf(attr)));
        }
    }

    private static readonly HashSet<string> ObsoleteAsyncMethods = new(StringComparer.Ordinal)
    {
        "DisplayAlert", "DisplayActionSheet", "FadeTo", "ScaleTo", "ScaleXTo", "ScaleYTo", "RelScaleTo",
        "RotateTo", "RotateXTo", "RotateYTo", "RelRotateTo", "TranslateTo", "LayoutTo",
    };

    /// <summary>Controls that MAUI 11 marks obsolete, with their replacement; shared with the XAML scan.</summary>
    internal static readonly Dictionary<string, string> ObsoleteControls = new(StringComparer.Ordinal)
    {
        ["ListView"] = "use `CollectionView`",
        ["TableView"] = "use `CollectionView` or a layout",
        ["TextCell"] = "cells are for `ListView` / `TableView`; use a `CollectionView` `DataTemplate`",
        ["ImageCell"] = "cells are for `ListView` / `TableView`; use a `CollectionView` `DataTemplate`",
        ["SwitchCell"] = "cells are for `ListView` / `TableView`; use a `CollectionView` `DataTemplate`",
        ["EntryCell"] = "cells are for `ListView` / `TableView`; use a `CollectionView` `DataTemplate`",
        ["ViewCell"] = "cells are for `ListView` / `TableView`; use a `CollectionView` `DataTemplate`",
        ["Frame"] = "use `Border`",
    };

    private static bool IsApplicationMainPage(AssignmentExpressionSyntax assignment)
    {
        if (assignment.Left is MemberAccessExpressionSyntax m)
        {
            var receiver = m.Expression.ToString();
            if (receiver.EndsWith("Application.Current", StringComparison.Ordinal))
                return true;
            if (receiver != "this")
                return false;
        }
        var cls = assignment.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault();
        return cls?.BaseList?.Types.Any(t => LastIdentifier(t.Type) == "Application") == true;
    }

    private static void InsertCreateMauiApp(CompilationUnitSyntax root, SourceText source, XamarinCSharpContext context, List<TextChange> changes)
    {
        var cls = root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .FirstOrDefault(c => c.BaseList?.Types.Any(t => LastIdentifier(t.Type) == "FormsApplicationDelegate"
                || (t is SimpleBaseTypeSyntax s && context.ProjectKind == XamarinProjectKind.Android && LastIdentifier(s.Type) == "Application" && IsAndroidApplicationClass(s))) == true);
        if (cls is null || cls.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Identifier.ValueText == "CreateMauiApp"))
            return;

        var newline = NewLineOf(source);
        var memberIndent = cls.Members.Count > 0 ? IndentOf(source, cls.Members[0]) : IndentOf(source, cls) + "    ";
        var call = context.CreateMauiAppCall ?? "MauiProgram.CreateMauiApp()";
        var insertion = $"{newline}{memberIndent}protected override MauiApp CreateMauiApp() => {call};{newline}";
        changes.Add(new TextChange(new TextSpan(cls.OpenBraceToken.Span.End, 0), insertion));
    }

    private static void AddMissingUsings(CompilationUnitSyntax root, SourceText source, SortedSet<string> required, List<TextChange> changes)
    {
        if (required.Count == 0)
            return;

        var present = new HashSet<string>(StringComparer.Ordinal);
        foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
        {
            var name = directive.Name?.ToString();
            if (name is null || directive.Alias is not null)
                continue;
            foreach (var mapped in MapNamespace(name, []) ?? [name])
                present.Add(mapped);
        }

        var missing = required.Where(r => !present.Contains(r)).ToList();
        if (missing.Count == 0)
            return;

        var newline = NewLineOf(source);
        var last = root.Usings.LastOrDefault();
        if (last is not null)
        {
            var indent = IndentOf(source, last);
            var text = string.Concat(missing.Select(m => $"{newline}{indent}using {m};"));
            changes.Add(new TextChange(new TextSpan(last.Span.End, 0), text));
        }
        else
        {
            var text = string.Concat(missing.Select(m => $"using {m};{newline}")) + newline;
            changes.Add(new TextChange(new TextSpan(root.FullSpan.Start, 0), text));
        }
    }

    private static List<TextChange> RemoveOverlaps(List<TextChange> changes)
    {
        var ordered = changes
            .OrderBy(c => c.Span.Start)
            .ThenByDescending(c => c.Span.Length)
            .ToList();
        var result = new List<TextChange>();
        var coveredEnd = -1;
        foreach (var change in ordered)
        {
            if (change.Span.Start < coveredEnd)
                continue;
            result.Add(change);
            coveredEnd = Math.Max(coveredEnd, change.Span.End);
        }

        return result;
    }

    private static TextChange RemoveWholeLine(SourceText source, SyntaxNode statement)
    {
        var startLine = source.Lines.GetLineFromPosition(statement.SpanStart);
        var endLine = source.Lines.GetLineFromPosition(statement.Span.End);
        var before = source.ToString(TextSpan.FromBounds(startLine.Start, statement.SpanStart));
        var after = source.ToString(TextSpan.FromBounds(statement.Span.End, endLine.End));
        if (string.IsNullOrWhiteSpace(before) && string.IsNullOrWhiteSpace(after))
            return new TextChange(TextSpan.FromBounds(startLine.Start, endLine.EndIncludingLineBreak), "");
        return new TextChange(statement.Span, "");
    }

    private static string IndentOf(SourceText source, SyntaxNode node)
    {
        var line = source.Lines.GetLineFromPosition(node.SpanStart);
        var lead = source.ToString(TextSpan.FromBounds(line.Start, node.SpanStart));
        return new string(lead.TakeWhile(char.IsWhiteSpace).ToArray());
    }

    private static string NewLineOf(SourceText source) =>
        source.ToString().Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    private static int LineOf(SyntaxNode node) =>
        node.SyntaxTree.GetLineSpan(node.Span).StartLinePosition.Line + 1;

    private static string LastIdentifier(SyntaxNode name) => name switch
    {
        QualifiedNameSyntax q => q.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax a => a.Name.Identifier.ValueText,
        SimpleNameSyntax s => s.Identifier.ValueText,
        _ => name.ToString()
    };
}
