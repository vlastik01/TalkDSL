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
        appSb.AppendLine("        #isDarkTheme -> false.");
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
        appSb.AppendLine("        #_ -> [ self forwardPage: page msg: msg model: model ]");
        appSb.AppendLine("    }");
        appSb.AppendLine("]");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> view: model dispatch: dispatch [");
        appSb.AppendLine("    <protocol: 'ui-views'>");
        appSb.AppendLine("    | stack page body |");
        appSb.AppendLine("    stack := model at: #stack.");
        appSb.AppendLine("    page := stack at: (stack size).");
        appSb.AppendLine("    body := (page asString) match: #{");
        foreach (var p in pages)
            appSb.AppendLine($"        #{p.Key} -> [ {p.Page.AppClassName} new view: model dispatch: dispatch ].");
        appSb.AppendLine($"        #_ -> [ {pages[0].Page.AppClassName} new view: model dispatch: dispatch ]");
        appSb.AppendLine("    }.");
        // Dock the bar and give the page the remaining height so star rows
        // (HeaderFooterPage 0.1*/0.8*/0.1*) pin the footer to the bottom.
        appSb.AppendLine("    ^ DockPanel new");
        appSb.AppendLine("        spacing: 0;");
        appSb.AppendLine("        fillHeight: true;");
        appSb.AppendLine("        pageKey: page;");
        appSb.AppendLine("        backgroundColor: '#F6F5FA';");
        appSb.AppendLine("        userAppTheme: #light;");
        appSb.AppendLine("        add: ((self navBar: model dispatch: dispatch) dock: #top; yourself);");
        appSb.AppendLine("        add: (NavStackChrome applyToScroll: body model: model);");
        appSb.AppendLine("        yourself");
        appSb.AppendLine("]");
        appSb.AppendLine();
        var menuKey = string.IsNullOrWhiteSpace(project.MenuPageName)
            ? null
            : TalkDSLNavStackEmitter.PageKey(project.MenuPageName);
        EmitNavBar(appSb, shellName, pages, menuKey, entryKey);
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

    private static void EmitNavBar(
        StringBuilder appSb,
        string shellName,
        List<(MauiPageInfo Page, string Key, string Title, bool HideBar)> pages,
        string? menuKey,
        string entryKey)
    {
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
        appSb.AppendLine("        color: '#17151F';");
        appSb.AppendLine("        alignment: #center;");
        appSb.AppendLine("        yourself.");
        appSb.AppendLine("    (stack size > 1)");
        appSb.AppendLine("        ifTrue: [");
        appSb.AppendLine("            ^ DockPanel new");
        appSb.AppendLine("                horizontalSpacing: 0;");
        appSb.AppendLine("                verticalSpacing: 0;");
        appSb.AppendLine("                backgroundColor: '#F6F5FA';");
        appSb.AppendLine("                add: (Label new");
        appSb.AppendLine("                    text: '‹';");
        appSb.AppendLine("                    fontSize: 32;");
        appSb.AppendLine("                    color: '#17151F';");
        appSb.AppendLine("                    width: 44;");
        appSb.AppendLine("                    alignment: #center;");
        appSb.AppendLine("                    dock: #left;");
        appSb.AppendLine("                    onTap: [ dispatch value: #pop ];");
        appSb.AppendLine("                    yourself);");
        appSb.AppendLine("                add: (Card new width: 44; height: 44; padding: 0; borderThickness: 0; backgroundColor: '#F6F5FA'; dock: #right; yourself);");
        appSb.AppendLine("                add: title;");
        appSb.AppendLine("                yourself");
        appSb.AppendLine("        ]");
        appSb.AppendLine("        ifFalse: [");
        appSb.AppendLine("            ^ DockPanel new");
        appSb.AppendLine("                horizontalSpacing: 0;");
        appSb.AppendLine("                verticalSpacing: 0;");
        appSb.AppendLine("                backgroundColor: '#F6F5FA';");
        if (menuKey is null)
        {
            appSb.AppendLine("                add: (Card new width: 16; height: 44; padding: 0; borderThickness: 0; backgroundColor: '#F6F5FA'; dock: #left; yourself);");
        }
        else
        {
            // MasterDetailPage.Master / FlyoutPage.Flyout page opens from ☰ on root pages.
            appSb.AppendLine($"                add: ((((page asString) = '{menuKey}') or: [ (page asString) = '{entryKey}' ])");
            appSb.AppendLine("                    ifTrue: [ Card new width: 44; height: 44; padding: 0; borderThickness: 0; backgroundColor: '#F6F5FA'; dock: #left; yourself ]");
            appSb.AppendLine("                    ifFalse: [ Label new");
            appSb.AppendLine("                        text: '☰';");
            appSb.AppendLine("                        fontSize: 22;");
            appSb.AppendLine("                        color: '#17151F';");
            appSb.AppendLine("                        width: 44;");
            appSb.AppendLine("                        alignment: #center;");
            appSb.AppendLine("                        dock: #left;");
            appSb.AppendLine($"                        onTap: [ dispatch value: #{{ #type -> #pushPage. #value -> #{menuKey} }} ];");
            appSb.AppendLine("                        yourself ]);");
        }
        appSb.AppendLine("                add: (Card new width: 16; height: 44; padding: 0; borderThickness: 0; backgroundColor: '#F6F5FA'; dock: #right; yourself);");
        appSb.AppendLine("                add: title;");
        appSb.AppendLine("                yourself");
        appSb.AppendLine("        ]");
        appSb.AppendLine("]");
        appSb.AppendLine();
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
            appSb.AppendLine($"    (name = '{p.Key}') ifTrue: [ ^ '{EscapeSt(p.Title)}' ].");
        appSb.AppendLine("    ^ name");
        appSb.AppendLine("]");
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
