using System.Globalization;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Lowers pages whose UI is built in C# (object initializers and CommunityToolkit.Maui.Markup chains)
/// into equivalent XAML, so they flow through <see cref="MauiXamlParser"/> like any XAML page.
/// </summary>
public sealed class MauiCSharpUiLowering
{
    static readonly XNamespace MauiNs = "http://schemas.microsoft.com/dotnet/2021/maui";
    static readonly XNamespace XNs = "http://schemas.microsoft.com/winfx/2009/xaml";

    static readonly HashSet<string> PageTypes = new(StringComparer.Ordinal)
    {
        "ContentPage", "Microsoft.Maui.Controls.ContentPage"
    };

    static readonly HashSet<string> MauiViews = new(StringComparer.Ordinal)
    {
        "Label", "Button", "Entry", "Editor", "Image", "ImageButton", "BoxView", "Frame", "Border",
        "Grid", "StackLayout", "VerticalStackLayout", "HorizontalStackLayout", "FlexLayout", "AbsoluteLayout",
        "ScrollView", "CollectionView", "ListView", "CarouselView", "RefreshView", "ContentView",
        "ActivityIndicator", "ProgressBar", "Switch", "CheckBox", "Slider", "Stepper", "SearchBar",
        "Picker", "DatePicker", "TimePicker", "RadioButton", "WebView", "IndicatorView", "SwipeView"
    };

    static readonly Dictionary<string, string> DefaultBindableProperty = new(StringComparer.Ordinal)
    {
        ["Label"] = "Text", ["Entry"] = "Text", ["Editor"] = "Text", ["Button"] = "Command",
        ["SearchBar"] = "Text", ["Image"] = "Source", ["ImageButton"] = "Command", ["Switch"] = "IsToggled",
        ["CheckBox"] = "IsChecked", ["Slider"] = "Value", ["Stepper"] = "Value", ["ProgressBar"] = "Progress",
        ["ActivityIndicator"] = "IsRunning", ["CollectionView"] = "ItemsSource", ["ListView"] = "ItemsSource",
        ["CarouselView"] = "ItemsSource", ["Picker"] = "SelectedItem", ["RefreshView"] = "IsRefreshing",
        ["DatePicker"] = "Date", ["TimePicker"] = "Time", ["RadioButton"] = "IsChecked", ["WebView"] = "Source"
    };

    static readonly Dictionary<string, string> SimpleMarkupSetters = new(StringComparer.Ordinal)
    {
        ["Text"] = "Text", ["TextColor"] = "TextColor", ["FontSize"] = "FontSize", ["BackgroundColor"] = "BackgroundColor",
        ["Padding"] = "Padding", ["Margin"] = "Margin", ["Placeholder"] = "Placeholder", ["Source"] = "Source",
        ["Opacity"] = "Opacity", ["MinHeight"] = "MinimumHeightRequest", ["MinWidth"] = "MinimumWidthRequest",
        ["Width"] = "WidthRequest", ["Height"] = "HeightRequest"
    };

    readonly string _root;
    readonly List<MauiMigrationDiagnostic> _diagnostics;
    readonly Dictionary<string, List<(TypeDeclarationSyntax Decl, string Rel)>> _types = new(StringComparer.Ordinal);
    readonly Dictionary<string, EnumDeclarationSyntax> _enums = new(StringComparer.Ordinal);

    string _currentRel = string.Empty;
    Dictionary<string, XElement> _assigned = new(StringComparer.Ordinal);

    public MauiCSharpUiLowering(string root, IEnumerable<string> csFiles, List<MauiMigrationDiagnostic> diagnostics)
    {
        _root = root;
        _diagnostics = diagnostics;
        foreach (var file in csFiles)
        {
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), path: file);
            var rel = Path.GetRelativePath(root, file);
            foreach (var type in tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                if (!_types.TryGetValue(type.Identifier.Text, out var list))
                    _types[type.Identifier.Text] = list = new();
                list.Add((type, rel));
            }
            foreach (var en in tree.GetRoot().DescendantNodes().OfType<EnumDeclarationSyntax>())
                _enums.TryAdd(en.Identifier.Text, en);
        }
    }

    public sealed record LoweredPage(string PageName, string CsFile, string XamlPath, string? NavBarBackground, string? NavBarTextColor, bool RefreshOnAppearing);

    /// <summary>Navigation chrome from <c>new NavigationPage(new XPage()) { BarBackgroundColor = … }</c>.</summary>
    public (string Page, string? BarBackground, string? BarText)? EntryNavigationPage { get; private set; }

    /// <summary>Lowers every C#-built page; returns the synthesized XAML files (written under obj/talkdsl-csharp-ui).</summary>
    public List<LoweredPage> LowerPages(ISet<string> pagesWithXaml)
    {
        DetectEntryNavigationPage();
        var result = new List<LoweredPage>();
        foreach (var (name, decls) in _types)
        {
            foreach (var (decl, rel) in decls)
            {
                if (decl is not ClassDeclarationSyntax cls || pagesWithXaml.Contains(name))
                    continue;
                if (cls.Modifiers.Any(SyntaxKind.AbstractKeyword) || !DerivesFrom(cls, PageTypes))
                    continue;
                if (cls.DescendantNodes().OfType<InvocationExpressionSyntax>()
                    .Any(i => i.Expression.ToString() == "InitializeComponent"))
                    continue;

                var lowered = LowerPage(cls, rel);
                if (lowered is null)
                    continue;
                var nav = EntryNavigationPage is { } e && e.Page == name ? e : default;
                result.Add(new LoweredPage(name, Path.Combine(_root, rel), lowered, nav.BarBackground, nav.BarText,
                    OnAppearingContains(cls, "IsRefreshing = true")));
            }
        }
        return result;
    }

    string? LowerPage(ClassDeclarationSyntax page, string rel)
    {
        _currentRel = rel;
        _assigned = new(StringComparer.Ordinal);
        var ctor = page.Members.OfType<ConstructorDeclarationSyntax>().FirstOrDefault(c => !c.Modifiers.Any(SyntaxKind.StaticKeyword));
        var body = CtorStatements(ctor).ToList();
        var contentAssign = body
            .Select(s => (s as ExpressionStatementSyntax)?.Expression as AssignmentExpressionSyntax)
            .FirstOrDefault(a => a is not null && a.Left.ToString() is "Content" or "this.Content");
        if (contentAssign is null)
        {
            Report(MauiDiagnosticSeverity.Warning, LineOf(page), page.Identifier.Text,
                $"C# page '{page.Identifier.Text}' does not assign Content in its constructor; not migrated.");
            return null;
        }

        var content = LowerVisual(contentAssign.Right, new());
        if (content is null)
            return null;

        foreach (var stmt in body)
        {
            if (stmt is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.AddAssignmentExpression } ev } &&
                ev.Left is MemberAccessExpressionSyntax evTarget &&
                _assigned.TryGetValue(evTarget.Expression.ToString(), out var target))
            {
                target.SetAttributeValue(evTarget.Name.Identifier.Text, HandlerName(ev.Right));
            }
        }

        var root = new XElement(MauiNs + "ContentPage",
            new XAttribute(XNamespace.Xmlns + "x", XNs.NamespaceName),
            new XAttribute(XNs + "Class", QualifiedName(page)));
        var title = PageTitle(page, ctor);
        if (!string.IsNullOrWhiteSpace(title))
            root.SetAttributeValue("Title", title);
        var vm = ViewModelType(page, body);
        if (vm is not null)
            root.SetAttributeValue(XNs + "DataType", vm);
        root.Add(content);

        var outPath = Path.Combine(_root, "obj", "talkdsl-csharp-ui", Path.ChangeExtension(rel, ".xaml"));
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        new XDocument(root).Save(outPath);
        Report(MauiDiagnosticSeverity.Info, LineOf(page), page.Identifier.Text,
            $"Lowered C#-built page '{page.Identifier.Text}' to XAML ({Path.GetRelativePath(_root, outPath)}).");
        return outPath;
    }

    static bool OnAppearingContains(ClassDeclarationSyntax page, string text)
    {
        var onAppearing = page.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.Text == "OnAppearing");
        return onAppearing is not null && onAppearing.ToString().Replace(" ", "").Contains(text.Replace(" ", ""), StringComparison.Ordinal);
    }

    // ---------- visuals ----------

    XElement? LowerVisual(ExpressionSyntax expr, Dictionary<string, string> env, int depth = 0)
    {
        if (depth > 12)
            return null;
        switch (expr)
        {
            case ParenthesizedExpressionSyntax p:
                return LowerVisual(p.Expression, env, depth + 1);
            case CastExpressionSyntax c:
                return LowerVisual(c.Expression, env, depth + 1);
            case ObjectCreationExpressionSyntax creation:
                return LowerCreation(creation, env, depth);
            case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax ma } inv when IsVisualExpression(ma.Expression):
            {
                var el = LowerVisual(ma.Expression, env, depth + 1);
                if (el is not null)
                    ApplyMarkup(el, ma.Name.Identifier.Text, inv.ArgumentList.Arguments, env);
                return el;
            }
            case InvocationExpressionSyntax inv:
            {
                var returned = ResolveMethodReturn(inv.Expression.ToString(), inv.ArgumentList.Arguments, env, out var callEnv, out var owner);
                return returned is null ? Unsupported(expr) : WithinClass(owner!, () => LowerVisual(returned, callEnv, depth + 1));
            }
            case IdentifierNameSyntax id:
            {
                var returned = ResolveMethodReturn(id.Identifier.Text, default, env, out var callEnv, out var owner);
                return returned is null ? Unsupported(expr) : WithinClass(owner!, () => LowerVisual(returned, callEnv, depth + 1));
            }
            case LambdaExpressionSyntax { ExpressionBody: { } body }:
                return LowerVisual(body, env, depth + 1);
            default:
                return Unsupported(expr);
        }
    }

    bool IsVisualExpression(ExpressionSyntax e) => e switch
    {
        ObjectCreationExpressionSyntax => true,
        ParenthesizedExpressionSyntax p => IsVisualExpression(p.Expression),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax ma } => IsVisualExpression(ma.Expression),
        _ => false
    };

    XElement? LowerCreation(ObjectCreationExpressionSyntax creation, Dictionary<string, string> env, int depth)
    {
        var typeName = SimpleTypeName(creation.Type);
        var mauiType = ResolveMauiType(typeName, out var customClass);
        if (mauiType is null)
            return Unsupported(creation);

        var el = new XElement(MauiNs + mauiType);
        if (customClass is not null)
        {
            // `class TitleLabel : Label { public TitleLabel() { FontSize = 16; … } }`
            foreach (var stmt in CtorStatements(customClass.Members.OfType<ConstructorDeclarationSyntax>().FirstOrDefault()))
                if (stmt is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } a })
                    ApplyProperty(el, a.Left.ToString().Replace("this.", ""), a.Right, env, depth);
        }

        if (creation.Initializer is { } init)
        {
            foreach (var item in init.Expressions)
            {
                if (item is AssignmentExpressionSyntax a)
                    ApplyProperty(el, a.Left.ToString(), a.Right, env, depth);
            }
        }
        return el;
    }

    void ApplyProperty(XElement el, string prop, ExpressionSyntax value, Dictionary<string, string> env, int depth)
    {
        switch (prop)
        {
            case "Content":
            {
                var child = LowerVisual(value, env, depth + 1);
                if (child is not null)
                    el.Add(child);
                return;
            }
            case "Children" when value is InitializerExpressionSyntax children:
                foreach (var c in children.Expressions)
                {
                    var child = LowerVisual(c, env, depth + 1);
                    if (child is not null)
                        el.Add(child);
                }
                return;
            case "ItemTemplate":
            {
                var template = LowerTemplate(value, env, depth);
                if (template is not null)
                    el.Add(new XElement(MauiNs + $"{el.Name.LocalName}.ItemTemplate", new XElement(MauiNs + "DataTemplate", template)));
                return;
            }
            case "Header" or "Footer":
            {
                var visual = LowerVisual(value, env, depth + 1);
                if (visual is not null)
                    el.Add(new XElement(MauiNs + $"{el.Name.LocalName}.{prop}", visual));
                return;
            }
            case "RowDefinitions" or "ColumnDefinitions":
            {
                var tracks = GridTracks(value, env);
                if (tracks is not null)
                    el.SetAttributeValue(prop, tracks);
                return;
            }
        }

        var v = Eval(value, env);
        if (v is null)
        {
            Report(MauiDiagnosticSeverity.Info, LineOf(value), prop,
                $"C# UI property '{prop} = {Trim(value)}' could not be evaluated statically; skipped.");
            return;
        }
        el.SetAttributeValue(prop, v);
    }

    XElement? LowerTemplate(ExpressionSyntax value, Dictionary<string, string> env, int depth)
    {
        if (value is ObjectCreationExpressionSyntax creation)
        {
            var typeName = SimpleTypeName(creation.Type);
            var args = creation.ArgumentList?.Arguments ?? default;
            if (typeName == "DataTemplate" && args.Count == 1)
            {
                var arg = args[0].Expression;
                if (arg is TypeOfExpressionSyntax typeOf)
                    return LowerViewType(SimpleTypeName(typeOf.Type), env, depth);
                return LowerVisual(arg, env, depth + 1);
            }

            // `class StoryDataTemplate : DataTemplate { public StoryDataTemplate() : base(CreateGrid) { } }`
            var cls = FindClass(typeName);
            if (cls is not null && DerivesFrom(cls, new HashSet<string> { "DataTemplate" }))
            {
                var ctor = cls.Members.OfType<ConstructorDeclarationSyntax>().FirstOrDefault();
                var baseArg = ctor?.Initializer?.ArgumentList.Arguments.FirstOrDefault()?.Expression;
                if (baseArg is not null)
                    return WithinClass(cls, () => baseArg is TypeOfExpressionSyntax t
                        ? LowerViewType(SimpleTypeName(t.Type), env, depth)
                        : LowerVisual(baseArg, env, depth + 1));
            }
        }
        return LowerVisual(value, env, depth + 1);
    }

    XElement? LowerViewType(string typeName, Dictionary<string, string> env, int depth)
    {
        var cls = FindClass(typeName);
        if (cls is null)
            return null;
        var ctor = cls.Members.OfType<ConstructorDeclarationSyntax>().FirstOrDefault();
        var content = CtorStatements(ctor)
            .Select(s => (s as ExpressionStatementSyntax)?.Expression as AssignmentExpressionSyntax)
            .FirstOrDefault(a => a?.Left.ToString() is "Content" or "View");
        return content is null ? null : WithinClass(cls, () => LowerVisual(content.Right, env, depth + 1));
    }

    ClassDeclarationSyntax? _scope;

    T WithinClass<T>(ClassDeclarationSyntax cls, Func<T> f)
    {
        var saved = _scope;
        _scope = cls;
        try { return f(); }
        finally { _scope = saved; }
    }

    void ApplyMarkup(XElement el, string method, SeparatedSyntaxList<ArgumentSyntax> args, Dictionary<string, string> env)
    {
        string? Arg(int i) => i < args.Count ? Eval(args[i].Expression, env) : null;
        string? Named(string name) => args.FirstOrDefault(a => a.NameColon?.Name.Identifier.Text == name) is { } a ? Eval(a.Expression, env) : null;

        switch (method)
        {
            case "Row" or "Column" or "RowSpan" or "ColumnSpan":
                if (Arg(0) is { } cell)
                    el.SetAttributeValue($"Grid.{method}", cell);
                return;
            case "Bind":
            {
                string? prop = null;
                var pathIndex = 0;
                if (args.Count > 0 && args[0].Expression is MemberAccessExpressionSyntax bp && bp.Name.Identifier.Text.EndsWith("Property", StringComparison.Ordinal))
                {
                    prop = bp.Name.Identifier.Text[..^"Property".Length];
                    pathIndex = 1;
                }
                prop ??= DefaultBindableProperty.GetValueOrDefault(el.Name.LocalName);
                var path = pathIndex < args.Count && args[pathIndex].NameColon is null ? Eval(args[pathIndex].Expression, env) : Named("path");
                if (prop is null)
                    return;
                var format = Named("stringFormat");
                var mode = Named("mode");
                var binding = "{Binding " + (string.IsNullOrEmpty(path) ? "." : path)
                    + (mode is null ? "" : $", Mode={mode}")
                    + (format is null ? "" : $", StringFormat='{format}'") + "}";
                el.SetAttributeValue(prop, binding);
                if (args.Any(a => a.NameColon?.Name.Identifier.Text == "converter"))
                    Report(MauiDiagnosticSeverity.Info, LineOf(args[0]), "Bind", $"Binding converter on {el.Name.LocalName}.{prop} is not lowered; bound value used as-is.");
                return;
            }
            case "Assign":
                if (args.Count == 1 && args[0].Expression is DeclarationExpressionSyntax { Designation: SingleVariableDesignationSyntax d })
                    _assigned[d.Identifier.Text] = el;
                else if (args.Count == 1 && args[0].Expression is IdentifierNameSyntax idArg)
                    _assigned[idArg.Identifier.Text] = el;
                return;
            case "Invoke":
                if (args.Count == 1 && args[0].Expression is LambdaExpressionSyntax { ExpressionBody: AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.AddAssignmentExpression } ev } &&
                    ev.Left is MemberAccessExpressionSyntax evMember)
                    el.SetAttributeValue(evMember.Name.Identifier.Text, HandlerName(ev.Right));
                return;
            case "Paddings" or "Margins":
            {
                var parts = Enumerable.Range(0, 4).Select(i => Arg(i) ?? "0");
                el.SetAttributeValue(method[..^1], string.Join(",", parts));
                return;
            }
            case "Font":
                if (Named("size") is { } size) el.SetAttributeValue("FontSize", size);
                if (Named("bold") == "True") el.SetAttributeValue("FontAttributes", "Bold");
                if (Named("family") is { } fam) el.SetAttributeValue("FontFamily", fam);
                return;
            case "Bold": el.SetAttributeValue("FontAttributes", "Bold"); return;
            case "Italic": el.SetAttributeValue("FontAttributes", "Italic"); return;
            case "Center": el.SetAttributeValue("HorizontalOptions", "Center"); el.SetAttributeValue("VerticalOptions", "Center"); return;
            case "CenterHorizontal": el.SetAttributeValue("HorizontalOptions", "Center"); return;
            case "CenterVertical": el.SetAttributeValue("VerticalOptions", "Center"); return;
            case "Start": el.SetAttributeValue("HorizontalOptions", "Start"); return;
            case "End": el.SetAttributeValue("HorizontalOptions", "End"); return;
            case "Fill": el.SetAttributeValue("HorizontalOptions", "Fill"); el.SetAttributeValue("VerticalOptions", "Fill"); return;
            case "TextCenter": el.SetAttributeValue("HorizontalTextAlignment", "Center"); el.SetAttributeValue("VerticalTextAlignment", "Center"); return;
            case "TextStart": el.SetAttributeValue("HorizontalTextAlignment", "Start"); return;
            case "TextEnd": el.SetAttributeValue("HorizontalTextAlignment", "End"); return;
            case "Size":
                if (Arg(0) is { } w) el.SetAttributeValue("WidthRequest", w);
                if ((Arg(1) ?? Arg(0)) is { } h) el.SetAttributeValue("HeightRequest", h);
                return;
        }

        if (SimpleMarkupSetters.TryGetValue(method, out var attr) && Arg(0) is { } value)
        {
            el.SetAttributeValue(attr, args.Count > 1 && method is "Padding" or "Margin"
                ? string.Join(",", Enumerable.Range(0, args.Count).Select(i => Arg(i) ?? "0"))
                : value);
            return;
        }

        Report(MauiDiagnosticSeverity.Info, LineOf(args.FirstOrDefault()), method,
            $"C# Markup call .{method}(…) on {el.Name.LocalName} is not lowered.");
    }

    string? GridTracks(ExpressionSyntax value, Dictionary<string, string> env)
    {
        if (value is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "Define" } } define)
        {
            var tracks = define.ArgumentList.Arguments.Select(a =>
                a.Expression is TupleExpressionSyntax tuple && tuple.Arguments.Count == 2
                    ? Eval(tuple.Arguments[1].Expression, env)
                    : Eval(a.Expression, env)).ToList();
            return tracks.All(t => t is not null) ? string.Join(",", tracks) : null;
        }
        return Eval(value, env);
    }

    // ---------- values ----------

    string? Eval(ExpressionSyntax expr, Dictionary<string, string> env, int depth = 0)
    {
        if (depth > 12)
            return null;
        switch (expr)
        {
            case LiteralExpressionSyntax lit:
                return lit.Token.Value switch
                {
                    bool b => b ? "True" : "False",
                    IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                    var o => o?.ToString()
                };
            case PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.UnaryMinusExpression } neg:
                return Eval(neg.Operand, env, depth + 1) is { } n ? "-" + n : null;
            case ParenthesizedExpressionSyntax p:
                return Eval(p.Expression, env, depth + 1);
            case IdentifierNameSyntax id:
                if (env.TryGetValue(id.Identifier.Text, out var bound))
                    return bound;
                return id.Identifier.Text switch
                {
                    "Auto" => "Auto",
                    "Star" => "*",
                    _ => ResolveStaticMember(_scope, id.Identifier.Text, env, depth)
                };
            case InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "nameof" } } nameOf:
                return nameOf.ArgumentList.Arguments[0].Expression switch
                {
                    MemberAccessExpressionSyntax m => m.Name.Identifier.Text,
                    var e => e.ToString()
                };
            case MemberAccessExpressionSyntax ma:
                return EvalMemberAccess(ma, env, depth);
            case ObjectCreationExpressionSyntax creation:
                return EvalCreation(creation, env, depth);
            case InvocationExpressionSyntax inv:
                return EvalInvocation(inv, env, depth);
            default:
                return null;
        }
    }

    string? EvalMemberAccess(MemberAccessExpressionSyntax ma, Dictionary<string, string> env, int depth)
    {
        var owner = ma.Expression.ToString().Split('.').Last();
        var member = ma.Name.Identifier.Text;
        switch (owner)
        {
            case "Colors" or "Color":
                return member;
            case "GridLength":
                return member switch { "Auto" => "Auto", "Star" => "*", _ => null };
            case "LayoutOptions" or "SelectionMode" or "TextAlignment" or "FontAttributes" or "LineBreakMode"
                or "ScrollOrientation" or "StackOrientation" or "ItemsLayoutOrientation" or "Keyboard" or "Aspect"
                or "TextTransform" or "TextDecorations" or "FlowDirection" or "GridUnitType":
                return member;
        }

        if (_enums.TryGetValue(owner, out var en))
        {
            var index = 0;
            foreach (var m in en.Members)
            {
                if (m.EqualsValue?.Value is LiteralExpressionSyntax { Token.Value: int explicitValue })
                    index = explicitValue;
                if (m.Identifier.Text == member)
                    return index.ToString(CultureInfo.InvariantCulture);
                index++;
            }
        }

        var cls = FindClass(owner);
        return cls is null ? null : ResolveStaticMember(cls, member, env, depth);
    }

    string? ResolveStaticMember(ClassDeclarationSyntax? cls, string member, Dictionary<string, string> env, int depth)
    {
        if (cls is null)
            return null;
        foreach (var m in cls.Members)
        {
            ExpressionSyntax? value = m switch
            {
                PropertyDeclarationSyntax p when p.Identifier.Text == member =>
                    p.ExpressionBody?.Expression ?? p.Initializer?.Value
                    ?? (p.AccessorList?.Accessors.FirstOrDefault(a => a.Keyword.IsKind(SyntaxKind.GetKeyword))?.ExpressionBody?.Expression),
                FieldDeclarationSyntax f => f.Declaration.Variables.FirstOrDefault(v => v.Identifier.Text == member)?.Initializer?.Value,
                _ => null
            };
            if (value is not null)
                return WithinClass(cls, () => Eval(value, env, depth + 1));
        }
        return null;
    }

    string? EvalCreation(ObjectCreationExpressionSyntax creation, Dictionary<string, string> env, int depth)
    {
        var type = SimpleTypeName(creation.Type);
        var args = (creation.ArgumentList?.Arguments ?? default).Select(a => Eval(a.Expression, env, depth + 1)).ToList();
        if (args.Any(a => a is null))
            return null;
        return type switch
        {
            "Thickness" when args.Count is 1 or 2 or 4 => string.Join(",", args),
            "GridLength" when args.Count == 1 => args[0],
            "GridLength" when args.Count == 2 => args[1] switch
            {
                "Star" => args[0] + "*",
                "Auto" => "Auto",
                _ => args[0]
            },
            "Color" when args.Count >= 3 => RgbHex(args),
            _ => null
        };
    }

    string? EvalInvocation(InvocationExpressionSyntax inv, Dictionary<string, string> env, int depth)
    {
        var callee = inv.Expression.ToString();
        var name = callee.Split('.').Last();
        var args = inv.ArgumentList.Arguments;
        string? Arg(int i) => i < args.Count ? Eval(args[i].Expression, env, depth + 1) : null;

        switch (name)
        {
            case "FromHex" or "FromArgb" or "Parse" when callee.StartsWith("Color", StringComparison.Ordinal):
                return Arg(0) is { } hex ? "#" + hex.TrimStart('#') : null;
            case "FromRgb" or "FromRgba" when callee.StartsWith("Color", StringComparison.Ordinal):
            {
                var parts = Enumerable.Range(0, args.Count).Select(Arg).ToList();
                return parts.Any(p => p is null) ? null : RgbHex(parts!);
            }
            case "Stars":
                return Arg(0) is { } n ? n + "*" : null;
            case "Absolute":
                return Arg(0);
        }

        var returned = ResolveMethodReturn(callee, args, env, out var callEnv, out var owner);
        return returned is null ? null : WithinClass(owner!, () => Eval(returned, callEnv, depth + 1));
    }

    static string? RgbHex(List<string> parts)
    {
        var bytes = new List<int>();
        foreach (var p in parts.Take(3))
        {
            if (!double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                return null;
            bytes.Add(d <= 1 && p.Contains('.') ? (int)Math.Round(d * 255) : (int)d);
        }
        return "#" + string.Concat(bytes.Select(b => Math.Clamp(b, 0, 255).ToString("X2", CultureInfo.InvariantCulture)));
    }

    /// <summary>Single-expression method in the current class (or <c>Type.Method</c>): returns its body with parameters bound.</summary>
    ExpressionSyntax? ResolveMethodReturn(string callee, SeparatedSyntaxList<ArgumentSyntax> args, Dictionary<string, string> env, out Dictionary<string, string> callEnv, out ClassDeclarationSyntax? owner)
    {
        callEnv = env;
        owner = null;
        var parts = callee.Split('.');
        var cls = parts.Length > 1 ? FindClass(parts[^2]) : _scope;
        var method = cls?.Members.OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.Text == parts[^1]);
        if (method is null)
            return null;

        var body = method.ExpressionBody?.Expression
            ?? (method.Body?.Statements.Count == 1 && method.Body.Statements[0] is ReturnStatementSyntax r ? r.Expression : null);
        if (body is null)
            return null;

        callEnv = new Dictionary<string, string>(env, StringComparer.Ordinal);
        var ps = method.ParameterList.Parameters;
        for (var i = 0; i < ps.Count && i < args.Count; i++)
            if (Eval(args[i].Expression, env) is { } v)
                callEnv[ps[i].Identifier.Text] = v;
        owner = cls;
        return body;
    }

    // ---------- page metadata ----------

    string? PageTitle(ClassDeclarationSyntax page, ConstructorDeclarationSyntax? ctor)
    {
        foreach (var stmt in CtorStatements(ctor))
            if (stmt is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax a } && a.Left.ToString() is "Title" or "this.Title")
                return Eval(a.Right, new());

        // `: base("Top Stories")` where the base page assigns `Title = pageTitle`.
        if (ctor?.Initializer is { ThisOrBaseKeyword.RawKind: (int)SyntaxKind.BaseKeyword } init &&
            BaseClass(page) is { } baseCls &&
            baseCls.Members.OfType<ConstructorDeclarationSyntax>().FirstOrDefault() is { } baseCtor)
        {
            foreach (var stmt in CtorStatements(baseCtor))
            {
                if (stmt is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax a } &&
                    a.Left.ToString() is "Title" or "this.Title" && a.Right is IdentifierNameSyntax param)
                {
                    var index = baseCtor.ParameterList.Parameters.IndexOf(p => p.Identifier.Text == param.Identifier.Text);
                    if (index >= 0 && index < init.ArgumentList.Arguments.Count)
                        return Eval(init.ArgumentList.Arguments[index].Expression, new());
                }
            }
        }
        return null;
    }

    string? ViewModelType(ClassDeclarationSyntax page, List<StatementSyntax> body)
    {
        foreach (var stmt in body)
            if (stmt is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { Right: ObjectCreationExpressionSyntax bc } a } &&
                a.Left.ToString() is "BindingContext" or "this.BindingContext")
                return SimpleTypeName(bc.Type);

        // `class NewsPage : BaseContentPage<NewsViewModel>`
        if (page.BaseList?.Types.FirstOrDefault()?.Type is GenericNameSyntax g)
            return g.TypeArgumentList.Arguments.Select(SimpleTypeName)
                .FirstOrDefault(t => t.EndsWith("ViewModel", StringComparison.Ordinal) || FindClass(t) is not null);
        return null;
    }

    void DetectEntryNavigationPage()
    {
        foreach (var (decl, _) in _types.Values.SelectMany(v => v))
        {
            if (decl is not ClassDeclarationSyntax cls || !DerivesFrom(cls, new HashSet<string> { "Application", "Microsoft.Maui.Controls.Application" }))
                continue;
            foreach (var nav in cls.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
                         .Where(o => SimpleTypeName(o.Type) == "NavigationPage"))
            {
                if (nav.ArgumentList?.Arguments.FirstOrDefault()?.Expression is not ObjectCreationExpressionSyntax inner)
                    continue;
                string? bar = null, text = null;
                foreach (var a in nav.Initializer?.Expressions.OfType<AssignmentExpressionSyntax>() ?? Enumerable.Empty<AssignmentExpressionSyntax>())
                {
                    if (a.Left.ToString() == "BarBackgroundColor") bar = Eval(a.Right, new());
                    if (a.Left.ToString() == "BarTextColor") text = Eval(a.Right, new());
                }
                EntryNavigationPage = (SimpleTypeName(inner.Type), bar, text);
                return;
            }
            foreach (var a in cls.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                         .Where(a => a.Left.ToString() == "MainPage" && a.Right is ObjectCreationExpressionSyntax))
            {
                EntryNavigationPage = (SimpleTypeName(((ObjectCreationExpressionSyntax)a.Right).Type), null, null);
                return;
            }
        }
    }

    // ---------- helpers ----------

    string? ResolveMauiType(string typeName, out ClassDeclarationSyntax? customClass)
    {
        customClass = null;
        if (MauiViews.Contains(typeName))
            return typeName;
        var cls = FindClass(typeName);
        for (var guard = 0; cls is not null && guard < 8; guard++)
        {
            customClass ??= cls;
            var baseName = BaseName(cls);
            if (baseName is null)
                return null;
            if (MauiViews.Contains(baseName))
                return baseName;
            cls = FindClass(baseName);
        }
        return null;
    }

    bool DerivesFrom(ClassDeclarationSyntax cls, ISet<string> targets)
    {
        for (var (c, guard) = (cls, 0); c is not null && guard < 8; guard++)
        {
            var baseName = BaseName(c);
            if (baseName is null)
                return false;
            if (targets.Contains(baseName))
                return true;
            c = FindClass(baseName);
        }
        return false;
    }

    ClassDeclarationSyntax? BaseClass(ClassDeclarationSyntax cls) => BaseName(cls) is { } b ? FindClass(b) : null;

    static string? BaseName(ClassDeclarationSyntax cls) =>
        cls.BaseList?.Types.FirstOrDefault()?.Type is { } t ? SimpleTypeName(t) : null;

    ClassDeclarationSyntax? FindClass(string name) =>
        _types.TryGetValue(name, out var list) ? list.Select(l => l.Decl).OfType<ClassDeclarationSyntax>().FirstOrDefault() : null;

    static string SimpleTypeName(TypeSyntax t) => t switch
    {
        GenericNameSyntax g => g.Identifier.Text,
        QualifiedNameSyntax q => SimpleTypeName(q.Right),
        AliasQualifiedNameSyntax a => SimpleTypeName(a.Name),
        SimpleNameSyntax s => s.Identifier.Text,
        _ => t.ToString()
    };

    static IEnumerable<StatementSyntax> CtorStatements(ConstructorDeclarationSyntax? ctor) =>
        ctor?.Body?.Statements ?? (IEnumerable<StatementSyntax>)Array.Empty<StatementSyntax>();

    static string HandlerName(ExpressionSyntax e) => e switch
    {
        IdentifierNameSyntax id => id.Identifier.Text,
        MemberAccessExpressionSyntax m => m.Name.Identifier.Text,
        _ => e.ToString()
    };

    static string QualifiedName(ClassDeclarationSyntax cls)
    {
        var ns = cls.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString();
        return string.IsNullOrEmpty(ns) ? cls.Identifier.Text : $"{ns}.{cls.Identifier.Text}";
    }

    XElement? Unsupported(SyntaxNode node)
    {
        Report(MauiDiagnosticSeverity.Gap, LineOf(node), "CSharpUI",
            $"C# UI expression is not lowered: {Trim(node)}");
        return null;
    }

    void Report(MauiDiagnosticSeverity severity, int? line, string subject, string message) =>
        _diagnostics.Add(new MauiMigrationDiagnostic(severity, _currentRel, line, subject, message));

    static int? LineOf(SyntaxNode? node) => node is null ? null : node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

    static string Trim(SyntaxNode node)
    {
        var s = node.ToString().ReplaceLineEndings(" ");
        return s.Length > 120 ? s[..117] + "..." : s;
    }
}
