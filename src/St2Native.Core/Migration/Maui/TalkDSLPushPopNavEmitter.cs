using System.Text;
using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// MAUI <c>Navigation.PushAsync</c> / <c>PopAsync</c> remigrates as one MVU stack
/// (<c>#stack</c> + <c>NavStackChrome</c>). Prefer <see cref="TalkDSLNavStackEmitter"/> when
/// the app also uses <c>InsertPageBefore</c>.
/// </summary>
internal static class TalkDSLPushPopNavEmitter
{
    public static bool TryAppendShell(
        MauiProjectInfo project,
        StringBuilder appSb,
        out string entryClassName)
    {
        entryClassName = "";
        if (!project.UsesPushPopNavigation ||
            project.UsesInsertPageNavigation ||
            project.Pages.Count < 2)
            return false;

        var shellName = project.ProjectName.EndsWith("App", StringComparison.Ordinal)
            ? project.ProjectName
            : project.ProjectName + "App";
        if (project.Pages.Any(p => p.AppClassName.Equals(shellName, StringComparison.Ordinal)))
            shellName += "Nav";

        var pages = project.Pages
            .Select(p => (
                Page: p,
                Key: TalkDSLNavStackEmitter.PageKey(p.PageName),
                Title: string.IsNullOrWhiteSpace(p.Title) ? PageTitle(p.PageName) : p.Title!,
                HideBar: p.HideNavigationBar))
            .ToList();
        var entryKey = TalkDSLNavStackEmitter.PageKey(project.EntryPageName ?? pages[0].Page.PageName);
        if (!pages.Any(p => p.Key.Equals(entryKey, StringComparison.OrdinalIgnoreCase)))
            entryKey = pages[0].Key;
        var second = pages.FirstOrDefault(p => !p.Key.Equals(entryKey, StringComparison.OrdinalIgnoreCase));
        if (second.Page is null)
            return false;
        var secondKey = second.Key;

        var menuKey = string.IsNullOrWhiteSpace(project.MenuPageName)
            ? null
            : TalkDSLNavStackEmitter.PageKey(project.MenuPageName);
        var menuPage = menuKey is null ? null : pages.FirstOrDefault(p => p.Key == menuKey).Page;
        var bar = ReadBarStyle(project);
        var contact = ReadContactSeed(project);
        var needsDate = NeedsConstructorDate(project);

        appSb.AppendLine();
        appSb.AppendLine($"\"NavigationPage PushAsync / PopAsync — {shellName}.\"");
        appSb.AppendLine($"SmalltalkMVUApp subclass: #{shellName}");
        appSb.AppendLine("    instanceVariableNames: ''");
        appSb.AppendLine("    classVariableNames: ''.");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> init [");
        appSb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        appSb.AppendLine("    ^ #{");
        appSb.AppendLine($"        #stack -> (#( ) addImmutable: #{entryKey}).");
        appSb.AppendLine("        #navTransition -> #none.");
        if (needsDate)
            appSb.AppendLine("        #date -> ('' nowUniversalSortableString).");
        foreach (var key in contact.Keys.OrderBy(k => k, StringComparer.Ordinal))
            appSb.AppendLine($"        #{key} -> ''.");
        var entryApp = pages.First(p => p.Key.Equals(entryKey, StringComparison.OrdinalIgnoreCase)).Page.AppClassName;
        appSb.AppendLine($"        #isDarkTheme -> {TalkDSLNavStackEmitter.IsDarkThemeFromEntryInit(entryApp)}.");
        if (menuPage is not null)
            appSb.AppendLine("        #menuOpen -> false.");
        var emittedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "isDarkTheme", "stack", "navTransition", "date"
        };
        foreach (var key in contact.Keys)
            emittedKeys.Add(key);
        foreach (var page in project.Pages)
        {
            if (page.UsesHeaderFooterChrome && emittedKeys.Add("originalTemplate"))
                appSb.AppendLine("        #originalTemplate -> true.");
            if (page.ViewModel is null)
                continue;
            foreach (var prop in page.ViewModel.Properties)
            {
                if (!emittedKeys.Add(prop.Key))
                    continue;
                appSb.AppendLine($"        #{prop.Key} -> {prop.TalkDSLDefault}.");
            }
            foreach (var seed in page.ShellSeedDefaults)
            {
                if (!emittedKeys.Add(seed.Key))
                    continue;
                appSb.AppendLine($"        #{seed.Key} -> {seed.Value}.");
            }
        }
        appSb.AppendLine("        #navReady -> true");
        appSb.AppendLine("    }");
        appSb.AppendLine("]");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> update: msg model: model [");
        appSb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        appSb.AppendLine("    | rawType msgType stack page next |");
        appSb.AppendLine("    rawType := msg at: #type.");
        appSb.AppendLine("    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].");
        appSb.AppendLine("    stack := model at: #stack.");
        appSb.AppendLine("    page := stack at: (stack size).");
        appSb.AppendLine("    ^ msgType match: #{");
        appSb.AppendLine("        #navigateButtonClicked -> [");
        appSb.AppendLine($"            ((page asString) = '{entryKey}')");
        appSb.AppendLine("                ifTrue: [");
        appSb.AppendLine("                    next := model.");
        foreach (var (key, value) in contact.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            appSb.AppendLine($"                    next := next at: #{key} putImmutable: {value}.");
        appSb.AppendLine($"                    NavStackChrome withNav: #push model: (next at: #stack putImmutable: (stack addImmutable: #{secondKey}))");
        appSb.AppendLine("                ]");
        appSb.AppendLine("                ifFalse: [");
        appSb.AppendLine("                    (stack size > 1)");
        appSb.AppendLine("                        ifTrue: [");
        appSb.AppendLine("                            NavStackChrome withNav: #pop model: (model at: #stack putImmutable: (stack removeAtImmutable: (stack size)))");
        appSb.AppendLine("                        ]");
        appSb.AppendLine("                        ifFalse: [ model ]");
        appSb.AppendLine("                ]");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #pop -> [");
        appSb.AppendLine("            (stack size > 1)");
        appSb.AppendLine("                ifTrue: [");
        appSb.AppendLine("                    NavStackChrome withNav: #pop model: (model at: #stack putImmutable: (stack removeAtImmutable: (stack size)))");
        appSb.AppendLine("                ]");
        appSb.AppendLine("                ifFalse: [ model ]");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #pushPage -> [");
        appSb.AppendLine("            | dest next |");
        appSb.AppendLine("            dest := msg at: #value.");
        appSb.AppendLine("            next := model.");
        AppendPushPageSeeds(appSb, project);
        appSb.AppendLine("            next := next at: #stack putImmutable: (stack addImmutable: dest).");
        appSb.AppendLine("            NavStackChrome withNav: #push model: next");
        appSb.AppendLine("        ].");
        if (menuPage is not null)
        {
            // MasterDetailPage: picking a menu item replaces Detail with a new root page (no back stack).
            appSb.AppendLine("        #setRootPage -> [");
            appSb.AppendLine("            | dest next |");
            appSb.AppendLine("            dest := msg at: #value.");
            appSb.AppendLine("            next := model.");
            AppendPushPageSeeds(appSb, project);
            appSb.AppendLine("            next at: #stack putImmutable: (#( ) addImmutable: dest)");
            appSb.AppendLine("        ].");
        }
        if (menuPage is not null)
        {
            // MasterDetailPage Popover: ☰ slides the Master over the current page; picking an item closes it.
            appSb.AppendLine("        #toggleMenu -> [ model at: #menuOpen putImmutable: ((model at: #menuOpen) == true) not ].");
            appSb.AppendLine("        #closeMenu -> [ model at: #menuOpen putImmutable: false ].");
            appSb.AppendLine("        #_ -> [");
            appSb.AppendLine("            ((model at: #menuOpen) == true)");
            appSb.AppendLine($"                ifTrue: [ {menuPage.AppClassName} new update: msg model: (model at: #menuOpen putImmutable: false) ]");
            appSb.AppendLine("                ifFalse: [ self forwardPage: page msg: msg model: model ] ]");
        }
        else
            appSb.AppendLine("        #_ -> [ self forwardPage: page msg: msg model: model ]");
        appSb.AppendLine("    }");
        appSb.AppendLine("]");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> view: model dispatch: dispatch [");
        appSb.AppendLine("    <protocol: 'ui-views'>");
        appSb.AppendLine(menuPage is null ? "    | stack page body |" : "    | stack page body shell |");
        appSb.AppendLine("    stack := model at: #stack.");
        appSb.AppendLine("    page := stack at: (stack size).");
        appSb.AppendLine("    body := (page asString) match: #{");
        foreach (var p in pages)
            appSb.AppendLine($"        #{p.Key} -> [ {p.Page.AppClassName} new view: model dispatch: dispatch ].");
        appSb.AppendLine($"        #_ -> [ {pages[0].Page.AppClassName} new view: model dispatch: dispatch ]");
        appSb.AppendLine("    }.");
        // Dock the bar and give the page the remaining height so star rows
        // (HeaderFooterPage 0.1*/0.8*/0.1*) pin the footer to the bottom.
        var shellStart = menuPage is null ? "    ^ " : "    shell := ";
        var pageBg = TalkDSLNavStackEmitter.PageBackground(project);
        if (bar.Transparent)
        {
            // Transparent NavigationPage bar (Android/iOS translucent): the page runs under the bar.
            appSb.AppendLine(shellStart + "Overlay new");
            appSb.AppendLine("        fillHeight: true;");
            appSb.AppendLine("        pageKey: page;");
            appSb.AppendLine($"        backgroundColor: '{pageBg}';");
            appSb.AppendLine($"        userAppTheme: {TalkDSLNavStackEmitter.UserAppThemeExpr};");
            appSb.AppendLine("        add: (NavStackChrome applyToScroll: body model: model);");
            appSb.AppendLine("        add: ((self navBar: model dispatch: dispatch) verticalAlignment: #start; yourself);");
        }
        else
        {
            appSb.AppendLine(shellStart + "DockPanel new");
            appSb.AppendLine("        spacing: 0;");
            appSb.AppendLine("        fillHeight: true;");
            appSb.AppendLine("        pageKey: page;");
            appSb.AppendLine($"        backgroundColor: '{pageBg}';");
            appSb.AppendLine($"        userAppTheme: {TalkDSLNavStackEmitter.UserAppThemeExpr};");
            appSb.AppendLine("        add: ((self navBar: model dispatch: dispatch) dock: #top; yourself);");
            appSb.AppendLine("        add: (NavStackChrome applyToScroll: body model: model);");
        }
        appSb.AppendLine(menuPage is null ? "        yourself" : "        yourself.");
        if (menuPage is not null)
        {
            appSb.AppendLine("    ((model at: #menuOpen) == true) ifFalse: [ ^ shell ].");
            appSb.AppendLine("    ^ Overlay new");
            appSb.AppendLine("        fillHeight: true;");
            appSb.AppendLine("        add: shell;");
            appSb.AppendLine("        add: (DockPanel new");
            appSb.AppendLine("            spacing: 0;");
            appSb.AppendLine("            fillHeight: true;");
            // Android DrawerLayout: screen width minus the 56dp edge, capped at 320 on larger screens.
            appSb.AppendLine("            add: (VerticalStack new");
            appSb.AppendLine("                width: ((Screen width < 600) ifTrue: [ Screen width - 56 ] ifFalse: [ 320 ]);");
            appSb.AppendLine("                dock: #left;");
            appSb.AppendLine("                backgroundColor: '#FFFFFF';");
            appSb.AppendLine($"                add: ({menuPage.AppClassName} new view: model dispatch: dispatch);");
            appSb.AppendLine("                yourself);");
            appSb.AppendLine("            add: (VerticalStack new");
            appSb.AppendLine("                backgroundColor: '#000000';");
            appSb.AppendLine("                opacity: 0.4;");
            appSb.AppendLine("                onTap: [ dispatch value: #closeMenu ];");
            appSb.AppendLine("                yourself);");
            appSb.AppendLine("            yourself);");
            appSb.AppendLine("        yourself");
        }
        appSb.AppendLine("]");
        appSb.AppendLine();
        EmitNavBar(appSb, shellName, pages, menuKey, entryKey, bar, project);
        EmitForwardPage(appSb, shellName, pages);

        entryClassName = shellName;
        return true;
    }

    private static void EmitForwardPage(
        StringBuilder appSb,
        string shellName,
        List<(MauiPageInfo Page, string Key, string Title, bool HideBar)> pages)
    {
        appSb.AppendLine($"{shellName} >> forwardPage: page msg: msg model: model [");
        appSb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        appSb.AppendLine("    ^ (page asString) match: #{");
        foreach (var p in pages)
            appSb.AppendLine($"        #{p.Key} -> [ {p.Page.AppClassName} new update: msg model: model ].");
        appSb.AppendLine("        #_ -> [ model ]");
        appSb.AppendLine("    }");
        appSb.AppendLine("]");
        appSb.AppendLine();
    }

    private readonly record struct BarStyle(bool Transparent, string Background, string Glyph);

    /// <summary>
    /// Bar look from the app's <c>NavigationPage</c> subclass (BarBackgroundColor / BarTextColor).
    /// Without one, the bar follows the app's Light/Dark page colors.
    /// </summary>
    private static BarStyle ReadBarStyle(MauiProjectInfo project)
    {
        var navPage = project.Pages.FirstOrDefault(p => p.NavBarBackground is not null || p.NavBarTextColor is not null);
        var background = navPage?.NavBarBackground?.Trim();
        var transparent = background is not null &&
                          (background.Equals("Transparent", StringComparison.OrdinalIgnoreCase) ||
                           background.Equals("#00000000", StringComparison.OrdinalIgnoreCase));
        string? Resolve(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            if (raw.Trim().StartsWith('#')) return raw.Trim();
            return project.StyleCatalog?.TryResolveColorToken(raw, out var hex) == true ? hex : null;
        }
        var bg = transparent ? "#00000000" : Resolve(background) ?? TalkDSLNavStackEmitter.PageBackground(project);
        var glyph = Resolve(navPage?.NavBarTextColor) ?? (transparent ? "#FFFFFF" : TalkDSLNavStackEmitter.TextPrimary(project));
        return new BarStyle(transparent, bg, glyph);
    }

    private static void EmitNavBar(
        StringBuilder appSb,
        string shellName,
        List<(MauiPageInfo Page, string Key, string Title, bool HideBar)> pages,
        string? menuKey,
        string entryKey,
        BarStyle bar,
        MauiProjectInfo project)
    {
        var bg = bar.Transparent ? "" : $"backgroundColor: '{bar.Background}'; ";
        var spacer = $"Card new width: 44; height: 44; padding: 0; borderThickness: 0; backgroundColor: '{bar.Background}'; dock: #left; yourself";
        appSb.AppendLine($"{shellName} >> navBar: model dispatch: dispatch [");
        appSb.AppendLine("    <protocol: 'ui-views'>");
        appSb.AppendLine("    | stack page title |");
        appSb.AppendLine("    stack := model at: #stack.");
        appSb.AppendLine("    page := stack at: (stack size).");
        appSb.AppendLine("    (self hidesNavBar: page)");
        appSb.AppendLine("        ifTrue: [ ^ VerticalStack new spacing: 0; yourself ].");
        appSb.AppendLine("    title := Label new");
        appSb.AppendLine("        text: (self pageTitle: page);");
        appSb.AppendLine("        fontSize: 17;");
        appSb.AppendLine("        fontFamily: 'InterSemiBold';");
        appSb.AppendLine($"        color: '{bar.Glyph}';");
        appSb.AppendLine("        alignment: #center;");
        appSb.AppendLine("        verticalAlignment: #center;");
        appSb.AppendLine("        yourself.");
        appSb.AppendLine("    (stack size > 1)");
        appSb.AppendLine("        ifTrue: [");
        appSb.AppendLine("            ^ DockPanel new");
        appSb.AppendLine("                horizontalSpacing: 0;");
        appSb.AppendLine("                verticalSpacing: 0;");
        if (!bar.Transparent)
            appSb.AppendLine($"                backgroundColor: '{bar.Background}';");
        else
            appSb.AppendLine("                height: 56;");
        appSb.AppendLine("                add: (Label new");
        appSb.AppendLine("                    text: '‹';");
        appSb.AppendLine("                    fontSize: 32;");
        appSb.AppendLine($"                    color: '{bar.Glyph}';");
        appSb.AppendLine("                    width: 44;");
        appSb.AppendLine("                    alignment: #center;");
        appSb.AppendLine("                    dock: #left;");
        appSb.AppendLine("                    onTap: [ dispatch value: #pop ];");
        appSb.AppendLine("                    yourself);");
        appSb.AppendLine("                add: (self toolbar: page dispatch: dispatch);");
        appSb.AppendLine("                add: title;");
        appSb.AppendLine("                yourself");
        appSb.AppendLine("        ]");
        appSb.AppendLine("        ifFalse: [");
        appSb.AppendLine("            ^ DockPanel new");
        appSb.AppendLine("                horizontalSpacing: 0;");
        appSb.AppendLine("                verticalSpacing: 0;");
        if (!bar.Transparent)
            appSb.AppendLine($"                backgroundColor: '{bar.Background}';");
        else
            appSb.AppendLine("                height: 56;");
        if (menuKey is null)
        {
            appSb.AppendLine($"                add: (Card new width: 16; height: 44; padding: 0; borderThickness: 0; backgroundColor: '{bar.Background}'; dock: #left; yourself);");
        }
        else
        {
            // MasterDetailPage.Master / FlyoutPage.Flyout page opens from ☰ on root pages.
            appSb.AppendLine($"                add: ((((page asString) = '{menuKey}') or: [ (page asString) = '{entryKey}' ])");
            appSb.AppendLine($"                    ifTrue: [ {spacer} ]");
            appSb.AppendLine("                    ifFalse: [ Label new");
            appSb.AppendLine("                        text: '☰';");
            appSb.AppendLine("                        fontSize: 22;");
            appSb.AppendLine($"                        color: '{bar.Glyph}';");
            appSb.AppendLine("                        width: 56;");
            appSb.AppendLine("                        alignment: #center;");
            appSb.AppendLine("                        verticalAlignment: #center;");
            appSb.AppendLine("                        dock: #left;");
            appSb.AppendLine("                        onTap: [ dispatch value: #toggleMenu ];");
            appSb.AppendLine("                        yourself ]);");
        }
        appSb.AppendLine("                add: (self toolbar: page dispatch: dispatch);");
        appSb.AppendLine("                add: title;");
        appSb.AppendLine("                yourself");
        appSb.AppendLine("        ]");
        appSb.AppendLine("]");
        appSb.AppendLine();
        EmitToolbar(appSb, shellName, pages, bar, project);
        appSb.AppendLine($"{shellName} >> hidesNavBar: page [");
        appSb.AppendLine("    <protocol: 'mvu-helpers'>");
        appSb.AppendLine("    | name |");
        appSb.AppendLine("    name := page asString.");
        foreach (var p in pages.Where(p => p.HideBar))
            appSb.AppendLine($"    (name = '{p.Key}') ifTrue: [ ^ true ].");
        appSb.AppendLine("    ^ false");
        appSb.AppendLine("]");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> pageTitle: page [");
        appSb.AppendLine("    <protocol: 'mvu-helpers'>");
        appSb.AppendLine("    | name |");
        appSb.AppendLine("    name := page asString.");
        foreach (var p in pages)
        {
            // A translucent bar shows only the page's own Title, as the device does.
            var title = bar.Transparent && string.IsNullOrWhiteSpace(p.Page.Title) ? "" : p.Title;
            appSb.AppendLine($"    (name = '{p.Key}') ifTrue: [ ^ '{EscapeSt(title)}' ].");
        }
        appSb.AppendLine("    ^ name");
        appSb.AppendLine("]");
    }

    /// <summary><c>ContentPage.ToolbarItems</c> → right-docked icons that send the bound command.</summary>
    private static void EmitToolbar(
        StringBuilder appSb,
        string shellName,
        List<(MauiPageInfo Page, string Key, string Title, bool HideBar)> pages,
        BarStyle bar,
        MauiProjectInfo project)
    {
        appSb.AppendLine($"{shellName} >> toolbar: page dispatch: dispatch [");
        appSb.AppendLine("    <protocol: 'ui-views'>");
        appSb.AppendLine("    | name |");
        appSb.AppendLine("    name := page asString.");
        foreach (var p in pages.Where(p => p.Page.ToolbarItems.Count > 0))
        {
            var items = new List<string>();
            foreach (var item in p.Page.ToolbarItems)
            {
                var tap = item.CommandPath is null
                    ? ""
                    : $" onTap: [ dispatch value: #{MauiNaming.CommandToMessageSymbol(MauiNaming.NormalizeCommandPath(item.CommandPath))} ];";
                if (!string.IsNullOrWhiteSpace(item.Icon) && !item.Icon.Contains('{'))
                {
                    var icon = Path.HasExtension(item.Icon) ? item.Icon : item.Icon + ".png";
                    items.Add($"(Image new source: '{EscapeSt(icon)}'; width: 24; height: 24; margin: '16,16,16,16'; verticalAlignment: #center;{tap} yourself)");
                }
                else
                {
                    var text = item.Text.Contains('{') ? "" : item.Text;
                    items.Add($"(Label new text: '{EscapeSt(text)}'; fontSize: 15; color: '{bar.Glyph}'; margin: '12,0,16,0'; verticalAlignment: #center;{tap} yourself)");
                }
            }
            appSb.AppendLine($"    (name = '{p.Key}') ifTrue: [ ^ HorizontalStack new spacing: 0; dock: #right; {string.Join(" ", items.Select(i => $"add: {i};"))} yourself ].");
        }
        foreach (var flyout in pages.Where(p => p.Page.IsFlyoutPage && !string.IsNullOrWhiteSpace(p.Page.DetailHostPageName)))
        {
            var detail = pages.FirstOrDefault(p =>
                p.Page.PageName.Equals(flyout.Page.DetailHostPageName, StringComparison.OrdinalIgnoreCase));
            if (detail.Page is null || detail.Page.ToolbarItems.Count == 0)
                continue;
            if (flyout.Page.ToolbarItems.Count > 0)
                continue;
            var items = new List<string>();
            foreach (var item in detail.Page.ToolbarItems)
            {
                var tap = item.CommandPath is null
                    ? ""
                    : $" onTap: [ dispatch value: #{MauiNaming.CommandToMessageSymbol(MauiNaming.NormalizeCommandPath(item.CommandPath))} ];";
                if (!string.IsNullOrWhiteSpace(item.Icon) && !item.Icon.Contains('{'))
                {
                    var icon = Path.HasExtension(item.Icon) ? item.Icon : item.Icon + ".png";
                    items.Add($"(Image new source: '{EscapeSt(icon)}'; width: 24; height: 24; margin: '16,16,16,16'; verticalAlignment: #center;{tap} yourself)");
                }
            }
            if (items.Count == 0)
                continue;
            appSb.AppendLine($"    (name = '{flyout.Key}') ifTrue: [ ^ HorizontalStack new spacing: 0; dock: #right; {string.Join(" ", items.Select(i => $"add: {i};"))} yourself ].");
        }
        appSb.AppendLine($"    ^ Card new width: 16; height: 44; padding: 0; borderThickness: 0; backgroundColor: '{bar.Background}'; dock: #right; yourself");
        appSb.AppendLine("]");
        appSb.AppendLine();
    }

    private static bool NeedsConstructorDate(MauiProjectInfo project)
    {
        foreach (var page in project.Pages)
        {
            if (string.IsNullOrWhiteSpace(page.CodeBehindFilePath) || !File.Exists(page.CodeBehindFilePath))
                continue;
            var text = File.ReadAllText(page.CodeBehindFilePath);
            if (Regex.IsMatch(text, @"ToString\s*\(\s*""u""\s*\)") ||
                Regex.IsMatch(text, @"dateLabel\.Text\s*="))
                return true;
        }
        return false;
    }

    private static Dictionary<string, string> ReadContactSeed(MauiProjectInfo project)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["initials"] = "'JD'",
            ["name"] = "'Jane Doe'",
            ["age"] = "'30'",
            ["occupation"] = "'Developer'",
            ["country"] = "'USA'"
        };
        foreach (var page in project.Pages)
        {
            if (string.IsNullOrWhiteSpace(page.CodeBehindFilePath) || !File.Exists(page.CodeBehindFilePath))
                continue;
            var text = File.ReadAllText(page.CodeBehindFilePath);
            var match = Regex.Match(
                text,
                @"new\s+Contact\s*\{(?<body>[^{}]*)\}",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (!match.Success)
                continue;
            foreach (Match prop in Regex.Matches(
                         match.Groups["body"].Value,
                         @"([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(""[^""]*""|-?\d+)",
                         RegexOptions.IgnoreCase))
            {
                var key = MauiNaming.ToCamelCase(prop.Groups[1].Value);
                var raw = prop.Groups[2].Value;
                fields[key] = raw.StartsWith('"')
                    ? MauiNaming.EscapeSmalltalkString(raw[1..^1])
                    : MauiNaming.EscapeSmalltalkString(raw);
            }
            if (fields.TryGetValue("name", out var nameLit))
            {
                var name = nameLit.Trim('\'');
                fields["initials"] = MauiNaming.EscapeSmalltalkString(Initials(name));
            }
            break;
        }
        return fields;
    }

    private static string Initials(string name)
    {
        var sb = new StringBuilder();
        foreach (var part in name.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Length > 0)
                sb.Append(char.ToUpperInvariant(part[0]));
        }
        return sb.ToString();
    }

    private static readonly HashSet<string> SharedShellKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "isDarkTheme", "status", "demoCount", "filterOptions", "searchText",
        "selectedFilter", "demoCatalog", "groups", "navReady", "stack", "navTransition",
        "noteText", "notes"
    };

    /// <summary>
    /// Pushing a page copies that page's list seeds. Pages share <c>#items</c>, and Live
    /// renders the shell model, so the destination seed must replace the previous list.
    /// </summary>
    private static void AppendPushPageSeeds(StringBuilder appSb, MauiProjectInfo project)
    {
        var branches = new List<(string Key, List<(string SeedKey, string Value)> Seeds)>();
        foreach (var page in project.Pages)
        {
            var seeds = page.ShellSeedDefaults
                .Where(kv => !SharedShellKeys.Contains(kv.Key))
                .Where(kv => !page.NavigationDataKeys.Contains(kv.Key))
                .Where(kv => kv.Value is not "''" and not "false" and not "true")
                .Select(kv => (kv.Key, kv.Value))
                .ToList();
            if (seeds.Count == 0)
                continue;
            branches.Add((TalkDSLNavStackEmitter.PageKey(page.PageName), seeds));
        }
        if (branches.Count == 0)
            return;

        appSb.AppendLine("            next := (dest asString) match: #{");
        foreach (var branch in branches)
        {
            appSb.AppendLine($"                #{branch.Key} -> [");
            appSb.AppendLine("                    | seeded |");
            appSb.AppendLine("                    seeded := next.");
            foreach (var seed in branch.Seeds)
                appSb.AppendLine($"                    seeded := seeded at: #{seed.SeedKey} putImmutable: {seed.Value}.");
            appSb.AppendLine("                    seeded");
            appSb.AppendLine("                ].");
        }
        appSb.AppendLine("                #_ -> [ next ]");
        appSb.AppendLine("            }.");
    }

    private static string PageTitle(string pageName)
    {
        // Xamarin MVVM "XView" pages (HomeView, BookingCalendarView) → "Home", "Booking Calendar".
        if (pageName.EndsWith("View", StringComparison.Ordinal) && pageName.Length > 4)
            return Regex.Replace(pageName[..^4], "(?<=[a-z])(?=[A-Z])", " ");

        var raw = pageName.EndsWith("Page", StringComparison.OrdinalIgnoreCase) && pageName.Length > 4
            ? pageName[..^4]
            : pageName;
        if (raw.Length == 0)
            return pageName;
        return char.ToUpperInvariant(raw[0]) + raw[1..] + " Page";
    }

    private static string EscapeSt(string value)
        => value.Replace("'", "''", StringComparison.Ordinal);
}
