using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Multi-page MAUI <c>AppShell</c> remigrates as one Flyout / tab hub.
/// Page classes stay; the hub owns chrome, search, and detail routes.
/// </summary>
internal static class TalkDSLShellChromeEmitter
{
    public static bool TryAppendShell(
        MauiProjectInfo project,
        StringBuilder appSb,
        out string entryClassName)
    {
        entryClassName = "";
        if (project.UsesInsertPageNavigation ||
            project.UsesPushPopNavigation ||
            project.UsesModalNavigation)
            return false;
        var chrome = project.ShellChrome;
        if (chrome is null || chrome.Routes.Count < 2)
            return false;

        var shellName = project.ProjectName.EndsWith("App", StringComparison.Ordinal)
            ? project.ProjectName
            : project.ProjectName + "App";
        if (project.Pages.Any(p => p.AppClassName.Equals(shellName, StringComparison.Ordinal)))
            shellName = project.ProjectName + "ShellApp";

        project.UsesShellChromeHub = true;
        var pages = project.Pages.ToDictionary(p => p.PageName, p => p, StringComparer.OrdinalIgnoreCase);
        var first = chrome.Routes[0];
        var flyoutItems = chrome.Routes
            .GroupBy(r => r.FlyoutTitle ?? r.Title, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
        var bottomTabs = chrome.Routes
            .Where(r => !string.IsNullOrWhiteSpace(r.Icon) &&
                        (r.Icon!.StartsWith("icon_", StringComparison.OrdinalIgnoreCase) ||
                         !string.IsNullOrWhiteSpace(r.TabGroup)))
            .GroupBy(r => r.FlyoutTitle ?? r.TabGroup ?? r.Title, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
        if (bottomTabs.Count == 0)
        {
            bottomTabs = flyoutItems
                .Where(r => !(r.FlyoutTitle ?? r.Title).Equals("About", StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        appSb.AppendLine();
        appSb.AppendLine($"\"MAUI AppShell flyout, tabs, search, and detail routes — {shellName}.\"");
        appSb.AppendLine($"SmalltalkMVUApp subclass: #{shellName}");
        appSb.AppendLine("    instanceVariableNames: ''");
        appSb.AppendLine("    classVariableNames: ''.");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> init [");
        appSb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        appSb.AppendLine("    ^ #{");
        appSb.AppendLine("        #isFlyoutOpen -> false.");
        appSb.AppendLine($"        #route -> {St(first.Route)}.");
        appSb.AppendLine("        #searchQuery -> ''.");
        appSb.AppendLine("        #selected -> nil.");
        appSb.AppendLine("        #stack -> #( ).");
        appSb.AppendLine("        #navTransition -> #none.");
        foreach (var route in chrome.Routes)
        {
            var key = ItemsKey(route);
            var seed = "#( )";
            if (pages.TryGetValue(route.PageName, out var page) && page.ViewModel is not null)
            {
                var items = page.ViewModel.Properties.FirstOrDefault(p =>
                    p.Key.Equals("items", StringComparison.OrdinalIgnoreCase) || p.IsCollection);
                if (items is not null && !string.IsNullOrWhiteSpace(items.TalkDSLDefault) &&
                    items.TalkDSLDefault != "''")
                    seed = items.TalkDSLDefault;
            }
            appSb.AppendLine($"        #{key} -> {seed}.");
        }
        appSb.AppendLine("        #name -> ''.");
        appSb.AppendLine("        #location -> ''.");
        appSb.AppendLine("        #details -> ''.");
        appSb.AppendLine("        #imageUrl -> ''");
        appSb.AppendLine("    }");
        appSb.AppendLine("]");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> update: msg model: model [");
        appSb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        appSb.AppendLine("    | rawType msgType next item stack |");
        appSb.AppendLine("    rawType := msg at: #type.");
        appSb.AppendLine("    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].");
        appSb.AppendLine("    ^ msgType match: #{");
        appSb.AppendLine("        #toggleFlyout -> [");
        appSb.AppendLine("            model at: #isFlyoutOpen putImmutable: (((model at: #isFlyoutOpen) == true) ifTrue: [ false ] ifFalse: [ true ])");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #closeFlyout -> [");
        appSb.AppendLine("            model at: #isFlyoutOpen putImmutable: false");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #selectFlyoutItem -> [");
        appSb.AppendLine("            next := model at: #route putImmutable: (self routeForFlyout: (msg at: #value) asString).");
        appSb.AppendLine("            next := next at: #isFlyoutOpen putImmutable: false.");
        appSb.AppendLine("            next := next at: #searchQuery putImmutable: ''.");
        appSb.AppendLine("            next := next at: #selected putImmutable: nil.");
        appSb.AppendLine("            next at: #stack putImmutable: #( )");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #selectBottomTab -> [");
        appSb.AppendLine("            next := model at: #route putImmutable: (self routeForFlyout: (msg at: #value) asString model: model).");
        appSb.AppendLine("            next := next at: #searchQuery putImmutable: ''.");
        appSb.AppendLine("            next := next at: #selected putImmutable: nil.");
        appSb.AppendLine("            next at: #stack putImmutable: #( )");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #selectTopTab -> [");
        appSb.AppendLine("            next := model at: #route putImmutable: (self routeForTopTab: (msg at: #value) asString model: model).");
        appSb.AppendLine("            next := next at: #searchQuery putImmutable: ''.");
        appSb.AppendLine("            next := next at: #selected putImmutable: nil.");
        appSb.AppendLine("            next at: #stack putImmutable: #( )");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #setSearchQuery -> [");
        appSb.AppendLine("            model at: #searchQuery putImmutable: (((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ])");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #collectionViewSelectionChanged -> [");
        appSb.AppendLine("            item := msg at: #value.");
        appSb.AppendLine("            next := model at: #selected putImmutable: item.");
        appSb.AppendLine("            next := next at: #searchQuery putImmutable: ''.");
        appSb.AppendLine("            next := next at: #name putImmutable: (((item at: #name) == nil) ifTrue: [ '' ] ifFalse: [ (item at: #name) asString ]).");
        appSb.AppendLine("            next := next at: #location putImmutable: (((item at: #location) == nil) ifTrue: [ '' ] ifFalse: [ (item at: #location) asString ]).");
        appSb.AppendLine("            next := next at: #details putImmutable: (((item at: #details) == nil) ifTrue: [ '' ] ifFalse: [ (item at: #details) asString ]).");
        appSb.AppendLine("            next := next at: #imageUrl putImmutable: (((item at: #imageUrl) == nil) ifTrue: [ '' ] ifFalse: [ (item at: #imageUrl) asString ]).");
        appSb.AppendLine("            stack := next at: #stack.");
        appSb.AppendLine("            stack := (stack == nil) ifTrue: [ #( ) ] ifFalse: [ stack ].");
        appSb.AppendLine("            NavStackChrome withNav: #push model: (next at: #stack putImmutable: (stack addImmutable: (self detailRouteFor: (model at: #route) asString)))");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #back -> [");
        appSb.AppendLine("            stack := model at: #stack.");
        appSb.AppendLine("            stack := (stack == nil) ifTrue: [ #( ) ] ifFalse: [ stack ].");
        appSb.AppendLine("            next := model at: #selected putImmutable: nil.");
        appSb.AppendLine("            NavStackChrome withNav: #pop model: (next at: #stack putImmutable: ((stack size) = 0 ifTrue: [ #( ) ] ifFalse: [ stack removeAtImmutable: (stack size) ]))");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #openUrl -> [ model ].");
        appSb.AppendLine("        #_ -> [ model ]");
        appSb.AppendLine("    }");
        appSb.AppendLine("]");
        appSb.AppendLine();

        EmitRouteHelpers(appSb, shellName, chrome, pages);
        EmitView(appSb, shellName, chrome, flyoutItems, bottomTabs, pages, project);
        entryClassName = shellName;
        return true;
    }

    private static void EmitRouteHelpers(
        StringBuilder sb,
        string shellName,
        MauiShellChrome chrome,
        Dictionary<string, MauiPageInfo> pages)
    {
        sb.AppendLine($"{shellName} >> routeForFlyout: title [");
        sb.AppendLine("    <protocol: 'helpers'>");
        foreach (var route in chrome.Routes
                     .GroupBy(r => r.FlyoutTitle ?? r.Title, StringComparer.OrdinalIgnoreCase))
        {
            sb.AppendLine($"    ((title asString) = {St(route.Key)}) ifTrue: [ ^ {St(route.First().Route)} ].");
        }
        sb.AppendLine($"    ^ {St(chrome.Routes[0].Route)}");
        sb.AppendLine("]");
        sb.AppendLine();
        sb.AppendLine($"{shellName} >> routeForFlyout: title model: model [");
        sb.AppendLine("    <protocol: 'helpers'>");
        sb.AppendLine("    | current |");
        sb.AppendLine("    current := (model at: #route) asString.");
        foreach (var group in chrome.Routes.Where(r => !string.IsNullOrWhiteSpace(r.TabGroup))
                     .GroupBy(r => r.FlyoutTitle ?? r.TabGroup!, StringComparer.OrdinalIgnoreCase))
        {
            sb.AppendLine($"    ((title asString) = {St(group.Key)}) ifTrue: [");
            foreach (var route in group)
                sb.AppendLine($"        (current = {St(route.Route)}) ifTrue: [ ^ {St(route.Route)} ].");
            sb.AppendLine($"        ^ {St(group.First().Route)}");
            sb.AppendLine("    ].");
        }
        sb.AppendLine("    ^ self routeForFlyout: title");
        sb.AppendLine("]");
        sb.AppendLine();
        sb.AppendLine($"{shellName} >> routeForTopTab: title model: model [");
        sb.AppendLine("    <protocol: 'helpers'>");
        foreach (var route in chrome.Routes.Where(r => !string.IsNullOrWhiteSpace(r.TabTitle)))
            sb.AppendLine($"    ((title asString) = {St(route.TabTitle!)}) ifTrue: [ ^ {St(route.Route)} ].");
        sb.AppendLine("    ^ (model at: #route) asString");
        sb.AppendLine("]");
        sb.AppendLine();
        sb.AppendLine($"{shellName} >> titleFor: route [");
        sb.AppendLine("    <protocol: 'helpers'>");
        foreach (var route in chrome.Routes)
            sb.AppendLine($"    ((route asString) = {St(route.Route)}) ifTrue: [ ^ {St(route.Title)} ].");
        foreach (var route in chrome.Routes)
        {
            var detail = DetailRoute(route);
            var detailTitle = DetailTitle(route, pages);
            sb.AppendLine($"    ((route asString) = {St(detail)}) ifTrue: [ ^ {St(detailTitle)} ].");
        }
        sb.AppendLine("    ^ route asString");
        sb.AppendLine("]");
        sb.AppendLine();
        sb.AppendLine($"{shellName} >> pageClassFor: route [");
        sb.AppendLine("    <protocol: 'helpers'>");
        foreach (var route in chrome.Routes)
        {
            var cls = pages.TryGetValue(route.PageName, out var page) ? page.AppClassName : route.PageName + "App";
            sb.AppendLine($"    ((route asString) = {St(route.Route)}) ifTrue: [ ^ {cls} ].");
            var detailPage = DetailPageName(route.PageName);
            if (pages.TryGetValue(detailPage, out var detail))
                sb.AppendLine($"    ((route asString) = {St(DetailRoute(route))}) ifTrue: [ ^ {detail.AppClassName} ].");
        }
        var fallback = pages.TryGetValue(chrome.Routes[0].PageName, out var firstPage)
            ? firstPage.AppClassName
            : chrome.Routes[0].PageName + "App";
        sb.AppendLine($"    ^ {fallback}");
        sb.AppendLine("]");
        sb.AppendLine();
        sb.AppendLine($"{shellName} >> detailRouteFor: route [");
        sb.AppendLine("    <protocol: 'helpers'>");
        foreach (var route in chrome.Routes)
            sb.AppendLine($"    ((route asString) = {St(route.Route)}) ifTrue: [ ^ {St(DetailRoute(route))} ].");
        sb.AppendLine("    ^ route asString");
        sb.AppendLine("]");
        sb.AppendLine();
        sb.AppendLine($"{shellName} >> itemsFor: route model: model [");
        sb.AppendLine("    <protocol: 'helpers'>");
        foreach (var route in chrome.Routes)
        {
            sb.AppendLine($"    ((route asString) = {St(route.Route)}) ifTrue: [ ^ model at: #{ItemsKey(route)} ].");
            sb.AppendLine($"    ((route asString) = {St(DetailRoute(route))}) ifTrue: [ ^ model at: #{ItemsKey(route)} ].");
        }
        sb.AppendLine($"    ^ model at: #{ItemsKey(chrome.Routes[0])}");
        sb.AppendLine("]");
        sb.AppendLine();
        sb.AppendLine($"{shellName} >> searchPlaceholderFor: route [");
        sb.AppendLine("    <protocol: 'helpers'>");
        foreach (var route in chrome.Routes)
        {
            var placeholder = pages.TryGetValue(route.PageName, out var page) &&
                              !string.IsNullOrWhiteSpace(page.SearchPlaceholder)
                ? page.SearchPlaceholder!
                : "Search " + route.Title.ToLowerInvariant();
            sb.AppendLine($"    ((route asString) = {St(route.Route)}) ifTrue: [ ^ {St(placeholder)} ].");
        }
        sb.AppendLine("    ^ 'Search'");
        sb.AppendLine("]");
        sb.AppendLine();
        sb.AppendLine($"{shellName} >> isDetail: model [");
        sb.AppendLine("    <protocol: 'helpers'>");
        sb.AppendLine("    | stack |");
        sb.AppendLine("    stack := model at: #stack.");
        sb.AppendLine("    ^ ((stack == nil) ifTrue: [ 0 ] ifFalse: [ stack size ]) > 0");
        sb.AppendLine("]");
        sb.AppendLine();
        sb.AppendLine($"{shellName} >> visibleItems: model [");
        sb.AppendLine("    <protocol: 'helpers'>");
        sb.AppendLine("    | query items |");
        sb.AppendLine("    items := self itemsFor: (model at: #route) asString model: model.");
        sb.AppendLine("    items := (items == nil) ifTrue: [ #( ) ] ifFalse: [ items ].");
        sb.AppendLine("    query := ((model at: #searchQuery) == nil) ifTrue: [ '' ] ifFalse: [ (model at: #searchQuery) asString ].");
        sb.AppendLine("    (query isEmpty) ifTrue: [ ^ items ].");
        sb.AppendLine("    ^ items select: [ :item | (((item at: #name) asString) asLowercase) includesSubstring: (query asLowercase) ]");
        sb.AppendLine("]");
        sb.AppendLine();
        sb.AppendLine($"{shellName} >> pageView: model dispatch: dispatch [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        sb.AppendLine("    | route pageClass pageModel items |");
        sb.AppendLine("    route := ((self isDetail: model) == true)");
        sb.AppendLine("        ifTrue: [ self detailRouteFor: (model at: #route) asString ]");
        sb.AppendLine("        ifFalse: [ (model at: #route) asString ].");
        sb.AppendLine("    pageClass := self pageClassFor: route.");
        sb.AppendLine("    pageModel := pageClass new init.");
        sb.AppendLine("    items := pageModel at: #items.");
        sb.AppendLine("    (items == nil) ifFalse: [");
        sb.AppendLine("        pageModel := pageModel at: #items putImmutable: (self itemsFor: (model at: #route) asString model: model)");
        sb.AppendLine("    ].");
        sb.AppendLine("    pageModel := pageModel at: #name putImmutable: (model at: #name).");
        sb.AppendLine("    pageModel := pageModel at: #location putImmutable: (model at: #location).");
        sb.AppendLine("    pageModel := pageModel at: #details putImmutable: (model at: #details).");
        sb.AppendLine("    pageModel := pageModel at: #imageUrl putImmutable: (model at: #imageUrl).");
        sb.AppendLine("    ^ pageClass new view: pageModel dispatch: dispatch");
        sb.AppendLine("]");
        sb.AppendLine();
    }

    private static void EmitView(
        StringBuilder sb,
        string shellName,
        MauiShellChrome chrome,
        List<MauiShellRoute> flyoutItems,
        List<MauiShellRoute> bottomTabs,
        Dictionary<string, MauiPageInfo> pages,
        MauiProjectInfo project)
    {
        sb.AppendLine($"{shellName} >> view: model dispatch: dispatch [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        if (chrome.FlyoutEnabled)
        {
            sb.AppendLine("    ^ Flyout new");
            sb.AppendLine("        isOpen: ((model at: #isFlyoutOpen) == true);");
            sb.AppendLine("        paneWidth: 320;");
            sb.AppendLine("        onDismiss: [ dispatch value: #closeFlyout ];");
            if (!string.IsNullOrWhiteSpace(chrome.FlyoutBackgroundImage))
            {
                sb.AppendLine("        flyout: (Overlay new");
                sb.AppendLine($"            add: (Image new source: {St(chrome.FlyoutBackgroundImage!)}; aspect: #aspectFill; yourself);");
                sb.AppendLine("            add: (self flyoutPane: model dispatch: dispatch);");
                sb.AppendLine("            yourself);");
            }
            else
            {
                sb.AppendLine("        flyout: (self flyoutPane: model dispatch: dispatch);");
            }
            sb.AppendLine("        detail: (self detailHost: model dispatch: dispatch);");
            sb.AppendLine("        yourself");
        }
        else
        {
            sb.AppendLine("    ^ self detailHost: model dispatch: dispatch");
        }
        sb.AppendLine("]");
        sb.AppendLine();

        sb.AppendLine($"{shellName} >> flyoutPane: model dispatch: dispatch [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        sb.AppendLine("    | current |");
        sb.AppendLine("    current := (model at: #route) asString.");
        sb.AppendLine("    ^ DockPanel new");
        sb.AppendLine("        fillHeight: true;");
        sb.AppendLine("        spacing: 0;");
        sb.AppendLine("        add: ((self flyoutFooter) dock: #bottom; yourself);");
        sb.AppendLine("        add: (VerticalStack new");
        sb.AppendLine("            spacing: 0;");
        sb.AppendLine("            add: (self flyoutHeader);");
        foreach (var item in flyoutItems)
        {
            var title = item.FlyoutTitle ?? item.Title;
            var icon = item.FlyoutIcon ?? item.Icon ?? "";
            sb.AppendLine($"            add: (self flyoutItem: {St(title)} icon: {St(icon)} route: {St(item.Route)} current: current dispatch: dispatch);");
        }
        foreach (var menu in chrome.MenuItems)
        {
            var url = string.IsNullOrWhiteSpace(menu.Url) ? "" : menu.Url!;
            sb.AppendLine($"            add: (self flyoutMenu: {St(menu.Text)} icon: {St(menu.Icon ?? "")} url: {St(url)} dispatch: dispatch);");
        }
        sb.AppendLine("            yourself);");
        sb.AppendLine("        yourself");
        sb.AppendLine("]");
        sb.AppendLine();

        EmitFlyoutHeader(sb, shellName, chrome, project);
        EmitFlyoutFooter(sb, shellName, chrome, project);

        sb.AppendLine($"{shellName} >> flyoutItem: title icon: icon route: route current: current dispatch: dispatch [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        sb.AppendLine("    ^ Card new");
        sb.AppendLine("        height: 52;");
        sb.AppendLine("        padding: '16,0';");
        sb.AppendLine("        cornerRadius: 0;");
        sb.AppendLine("        borderThickness: 0;");
        sb.AppendLine("        backgroundColor: ((current = (route asString)) ifTrue: [ '{AppThemeBinding Light=#F4ECE2, Dark=#2F2823}' ] ifFalse: [ 'transparent' ]);");
        sb.AppendLine("        onTap: [ dispatch value: #{ #type -> #selectFlyoutItem. #value -> title } ];");
        sb.AppendLine("        add: (HorizontalStack new");
        sb.AppendLine("            spacing: 14;");
        sb.AppendLine("            add: (Image new source: (icon asString); width: 28; height: 28; yourself);");
        sb.AppendLine("            add: (Label new text: (title asString); fontSize: 16; verticalAlignment: #center; yourself);");
        sb.AppendLine("            yourself);");
        sb.AppendLine("        yourself");
        sb.AppendLine("]");
        sb.AppendLine();
        sb.AppendLine($"{shellName} >> flyoutMenu: title icon: icon url: url dispatch: dispatch [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        sb.AppendLine("    ^ Card new");
        sb.AppendLine("        height: 52;");
        sb.AppendLine("        padding: '16,0';");
        sb.AppendLine("        cornerRadius: 0;");
        sb.AppendLine("        borderThickness: 0;");
        sb.AppendLine("        backgroundColor: 'transparent';");
        sb.AppendLine("        onTap: [ dispatch value: #{ #type -> #openUrl. #value -> url } ];");
        sb.AppendLine("        add: (HorizontalStack new");
        sb.AppendLine("            spacing: 14;");
        sb.AppendLine("            add: (Image new source: (icon asString); width: 28; height: 28; yourself);");
        sb.AppendLine("            add: (Label new text: (title asString); fontSize: 16; verticalAlignment: #center; yourself);");
        sb.AppendLine("            yourself);");
        sb.AppendLine("        yourself");
        sb.AppendLine("]");
        sb.AppendLine();

        sb.AppendLine($"{shellName} >> detailHost: model dispatch: dispatch [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        sb.AppendLine("    | body |");
        sb.AppendLine("    body := DockPanel new");
        sb.AppendLine("        fillHeight: true;");
        sb.AppendLine("        spacing: 0;");
        sb.AppendLine("        add: ((self shellChrome: model dispatch: dispatch) dock: #top; yourself);");
        sb.AppendLine("        add: (self pageBody: model dispatch: dispatch);");
        sb.AppendLine("        yourself.");
        if (bottomTabs.Count > 0)
        {
            sb.AppendLine("    ^ Overlay new");
            sb.AppendLine("        add: body;");
            sb.AppendLine("        add: ((self bottomTabs: model dispatch: dispatch) alignment: #center; verticalAlignment: #end; margin: '0,0,0,18'; yourself);");
            sb.AppendLine("        yourself");
        }
        else
        {
            sb.AppendLine("    ^ body");
        }
        sb.AppendLine("]");
        sb.AppendLine();

        sb.AppendLine($"{shellName} >> shellChrome: model dispatch: dispatch [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        sb.AppendLine("    | bar route |");
        sb.AppendLine("    route := (model at: #route) asString.");
        sb.AppendLine("    bar := VerticalStack new");
        sb.AppendLine("        spacing: 0;");
        sb.AppendLine("        add: (DockPanel new");
        sb.AppendLine("            spacing: 0;");
        if (chrome.FlyoutEnabled)
        {
            sb.AppendLine("            add: ((Hamburger new");
            sb.AppendLine("                onTap: [ dispatch value: #toggleFlyout ];");
            sb.AppendLine("                yourself) dock: #left; yourself);");
        }
        sb.AppendLine("            add: (Label new");
        sb.AppendLine("                text: (self titleFor: (((self isDetail: model) == true) ifTrue: [ self detailRouteFor: route ] ifFalse: [ route ]));");
        sb.AppendLine("                fontSize: 17;");
        sb.AppendLine("                alignment: #center;");
        sb.AppendLine("                verticalAlignment: #center;");
        sb.AppendLine("                yourself);");
        sb.AppendLine("            yourself);");
        sb.AppendLine("        yourself.");
        sb.AppendLine("    ((self isDetail: model) == true) ifTrue: [");
        sb.AppendLine("        ^ DockPanel new");
        sb.AppendLine("            spacing: 0;");
        sb.AppendLine("            add: ((Label new text: '‹'; fontSize: 28; margin: '12,0,8,0'; onTap: [ dispatch value: #back ]; yourself) dock: #left; yourself);");
        sb.AppendLine("            add: (Label new text: (self titleFor: (self detailRouteFor: route)); fontSize: 17; alignment: #center; verticalAlignment: #center; yourself);");
        sb.AppendLine("            yourself");
        sb.AppendLine("    ].");
        sb.AppendLine("    bar add: (TextField new");
        sb.AppendLine("        searchBar;");
        sb.AppendLine("        text: (((model at: #searchQuery) == nil) ifTrue: [ '' ] ifFalse: [ (model at: #searchQuery) asString ]);");
        sb.AppendLine("        placeholder: (self searchPlaceholderFor: route);");
        sb.AppendLine("        onChange: [ :text | dispatch value: #{ #type -> #setSearchQuery. #value -> text } ];");
        sb.AppendLine("        yourself).");
        var topTabs = chrome.Routes.Where(r => !string.IsNullOrWhiteSpace(r.TabGroup)).ToList();
        if (topTabs.Count > 0)
        {
            sb.AppendLine("    bar add: (self topTabs: model dispatch: dispatch).");
        }
        sb.AppendLine("    ^ bar");
        sb.AppendLine("]");
        sb.AppendLine();

        if (topTabs.Count > 0)
        {
            sb.AppendLine($"{shellName} >> topTabs: model dispatch: dispatch [");
            sb.AppendLine("    <protocol: 'ui-views'>");
            sb.AppendLine("    | route row |");
            sb.AppendLine("    route := (model at: #route) asString.");
            sb.AppendLine("    row := HorizontalStack new spacing: 24; padding: '16,0,16,8'; yourself.");
            foreach (var group in topTabs.GroupBy(r => r.TabGroup!, StringComparer.OrdinalIgnoreCase))
            {
                foreach (var tab in group)
                {
                    sb.AppendLine($"    ((route = {St(group.First().Route)}) or: [ route = {St(tab.Route)} ]) ifTrue: [");
                    sb.AppendLine($"        row add: (Label new text: {St(tab.TabTitle ?? tab.Title)}; onTap: [ dispatch value: #{{ #type -> #selectTopTab. #value -> {St(tab.TabTitle ?? tab.Title)} }} ]; yourself)");
                    sb.AppendLine("    ].");
                }
            }
            sb.AppendLine("    ^ row");
            sb.AppendLine("]");
            sb.AppendLine();
        }

        sb.AppendLine($"{shellName} >> pageBody: model dispatch: dispatch [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        sb.AppendLine("    | query suggestions |");
        sb.AppendLine("    query := ((model at: #searchQuery) == nil) ifTrue: [ '' ] ifFalse: [ (model at: #searchQuery) asString ].");
        sb.AppendLine("    suggestions := (query isEmpty) ifTrue: [ nil ] ifFalse: [ self searchSuggestions: model dispatch: dispatch ].");
        sb.AppendLine("    ^ Overlay new");
        sb.AppendLine("        add: (self pageView: model dispatch: dispatch);");
        sb.AppendLine("        add: ((suggestions == nil)");
        sb.AppendLine("            ifTrue: [ Label new text: ''; height: 0; yourself ]");
        sb.AppendLine("            ifFalse: [ suggestions ]);");
        sb.AppendLine("        yourself");
        sb.AppendLine("]");
        sb.AppendLine();
        sb.AppendLine($"{shellName} >> searchSuggestions: model dispatch: dispatch [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        sb.AppendLine("    | items |");
        sb.AppendLine("    items := self visibleItems: model.");
        sb.AppendLine("    ^ Card new");
        sb.AppendLine("        margin: '8,4,8,0';");
        sb.AppendLine("        padding: 0;");
        sb.AppendLine("        cornerRadius: 16;");
        sb.AppendLine("        alignment: #stretch;");
        sb.AppendLine("        verticalAlignment: #start;");
        sb.AppendLine("        add: (items inject: (VerticalStack new spacing: 0; yourself) into: [ :col :item |");
        sb.AppendLine("            col add: (Label new");
        sb.AppendLine("                text: ((item at: #name) asString);");
        sb.AppendLine("                padding: '12,8';");
        sb.AppendLine("                onTap: [ dispatch value: #{ #type -> #collectionViewSelectionChanged. #value -> item } ];");
        sb.AppendLine("                yourself)");
        sb.AppendLine("        ]);");
        sb.AppendLine("        yourself");
        sb.AppendLine("]");
        sb.AppendLine();

        if (bottomTabs.Count > 0)
        {
            sb.AppendLine($"{shellName} >> bottomTabs: model dispatch: dispatch [");
            sb.AppendLine("    <protocol: 'ui-views'>");
            sb.AppendLine("    | route row |");
            sb.AppendLine("    route := (model at: #route) asString.");
            sb.AppendLine("    row := HorizontalStack new spacing: 4; yourself.");
            foreach (var tab in bottomTabs)
            {
                var title = tab.FlyoutTitle ?? tab.TabGroup ?? tab.Title;
                sb.AppendLine($"    row add: (Label new text: {St(title)}; onTap: [ dispatch value: #{{ #type -> #selectBottomTab. #value -> {St(title)} }} ]; yourself).");
            }
            sb.AppendLine("    ^ Card new padding: '8,6'; cornerRadius: 28; add: row; yourself");
            sb.AppendLine("]");
            sb.AppendLine();
        }
    }

    private static void EmitFlyoutHeader(
        StringBuilder sb,
        string shellName,
        MauiShellChrome chrome,
        MauiProjectInfo project)
    {
        sb.AppendLine($"{shellName} >> flyoutHeader [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        var labels = new List<string>();
        var images = new List<string>();
        CollectContentViewVisuals(project.RootDirectory, chrome.FlyoutHeaderClass, labels, images);
        sb.AppendLine("    ^ VerticalStack new");
        sb.AppendLine("        padding: 16;");
        sb.AppendLine("        spacing: 4;");
        if (images.Count > 0)
        {
            sb.AppendLine("        add: (HorizontalStack new");
            sb.AppendLine("            spacing: 2;");
            foreach (var image in images)
                sb.AppendLine($"            add: (Image new source: {St(image)}; width: 40; height: 40; yourself);");
            sb.AppendLine("            yourself);");
        }
        foreach (var label in labels)
            sb.AppendLine($"        add: (Label new text: {St(label)}; fontSize: 22; yourself);");
        if (labels.Count == 0 && images.Count == 0)
            sb.AppendLine($"        add: (Label new text: {St(project.ProjectName)}; fontSize: 22; yourself);");
        sb.AppendLine("        yourself");
        sb.AppendLine("]");
        sb.AppendLine();
    }

    private static void EmitFlyoutFooter(
        StringBuilder sb,
        string shellName,
        MauiShellChrome chrome,
        MauiProjectInfo project)
    {
        sb.AppendLine($"{shellName} >> flyoutFooter [");
        sb.AppendLine("    <protocol: 'ui-views'>");
        var labels = new List<string>();
        var images = new List<string>();
        CollectContentViewVisuals(project.RootDirectory, chrome.FlyoutFooterClass, labels, images);
        sb.AppendLine("    ^ VerticalStack new");
        sb.AppendLine("        padding: '20,12,20,28';");
        sb.AppendLine("        spacing: 4;");
        if (labels.Count > 0)
            sb.AppendLine($"        add: (Label new text: {St(labels[0])}; alignment: #center; yourself);");
        else
            sb.AppendLine($"        add: (Label new text: {St(project.ProjectName)}; alignment: #center; yourself);");
        sb.AppendLine("        add: (Label new");
        sb.AppendLine("            text: (('' nowMonthName) , ' ' , (('' todayDateString) copyFrom: 9 to: 10) , ', ' , (('' todayDateString) copyFrom: 1 to: 4));");
        sb.AppendLine("            fontSize: 13;");
        sb.AppendLine("            alignment: #center;");
        sb.AppendLine("            yourself);");
        sb.AppendLine("        yourself");
        sb.AppendLine("]");
        sb.AppendLine();
    }

    private static void CollectContentViewVisuals(
        string root,
        string? className,
        List<string> labels,
        List<string> images)
    {
        if (string.IsNullOrWhiteSpace(className) || string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            return;
        var file = Directory.GetFiles(root, className + ".xaml", SearchOption.AllDirectories).FirstOrDefault();
        if (file is null)
            return;
        try
        {
            var doc = XDocument.Load(file);
            foreach (var label in doc.Descendants().Where(e => e.Name.LocalName == "Label"))
            {
                var text = label.Attribute("Text")?.Value;
                if (!string.IsNullOrWhiteSpace(text) && !text.StartsWith('{'))
                    labels.Add(text);
            }
            foreach (var image in doc.Descendants().Where(e => e.Name.LocalName == "Image"))
            {
                var source = image.Attribute("Source")?.Value;
                if (!string.IsNullOrWhiteSpace(source) && !source.StartsWith('{'))
                    images.Add(source);
            }
        }
        catch
        {
        }
    }

    private static string ItemsKey(MauiShellRoute route)
        => MauiNaming.ToCamelCase(route.Route.Replace("-", "", StringComparison.Ordinal)) + "Items";

    private static string DetailRoute(MauiShellRoute route)
    {
        var page = route.PageName;
        if (page.EndsWith("Page", StringComparison.OrdinalIgnoreCase))
            page = page[..^4];
        if (page.EndsWith("s", StringComparison.OrdinalIgnoreCase) && page.Length > 1)
            page = page[..^1];
        return page.ToLowerInvariant() + "details";
    }

    private static string DetailPageName(string listPage)
    {
        var stem = listPage.EndsWith("Page", StringComparison.OrdinalIgnoreCase)
            ? listPage[..^4]
            : listPage;
        if (stem.EndsWith("s", StringComparison.OrdinalIgnoreCase) && stem.Length > 1)
            stem = stem[..^1];
        return stem + "DetailPage";
    }

    private static string DetailTitle(MauiShellRoute route, Dictionary<string, MauiPageInfo> pages)
    {
        var name = DetailPageName(route.PageName);
        return pages.ContainsKey(name) ? route.Title.TrimEnd('s') + " Details" : route.Title;
    }

    private static string St(string value) => MauiNaming.EscapeSmalltalkString(value);
}
