using System.Text;
using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// NavigationPage <c>InsertPageBefore</c> + <c>PopAsync</c> / <c>PopToRootAsync</c>
/// remigrates as one MVU stack (#stack + NavStackChrome + pageKey:).
/// </summary>
internal static class TalkDSLNavStackEmitter
{
    public static bool TryAppendShell(
        MauiProjectInfo project,
        StringBuilder appSb,
        out string entryClassName)
    {
        entryClassName = "";
        if (!project.UsesInsertPageNavigation || project.Pages.Count < 2)
            return false;

        var shellName = project.ProjectName.EndsWith("App", StringComparison.Ordinal)
            ? project.ProjectName
            : project.ProjectName + "App";
        if (project.Pages.Any(p => p.AppClassName.Equals(shellName, StringComparison.Ordinal)))
            shellName += "Nav";

        var pages = project.Pages
            .Select(p => (Page: p, Key: PageKey(p.PageName), Title: PageTitle(p.PageName)))
            .ToList();
        var entryKey = PageKey(project.EntryPageName ?? pages[0].Page.PageName);
        if (!pages.Any(p => p.Key.Equals(entryKey, StringComparison.OrdinalIgnoreCase)))
            entryKey = pages[0].Key;

        var (user, pass) = ReadDemoCredentials(project.RootDirectory);
        var loginKey = pages.FirstOrDefault(p => p.Key.Equals("login", StringComparison.OrdinalIgnoreCase)).Key
                       ?? entryKey;
        var signKey = pages.FirstOrDefault(p => p.Key.Contains("sign", StringComparison.OrdinalIgnoreCase)).Key;
        var mainKey = pages.FirstOrDefault(p => p.Key.Equals("main", StringComparison.OrdinalIgnoreCase)).Key
                      ?? pages.Last().Key;

        appSb.AppendLine();
        appSb.AppendLine($"\"NavigationPage InsertPageBefore + PopAsync / PopToRootAsync — {shellName}.\"");
        appSb.AppendLine($"SmalltalkMVUApp subclass: #{shellName}");
        appSb.AppendLine("    instanceVariableNames: ''");
        appSb.AppendLine("    classVariableNames: ''.");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> init [");
        appSb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        appSb.AppendLine("    ^ #{");
        appSb.AppendLine($"        #stack -> (#( ) addImmutable: #{entryKey}).");
        appSb.AppendLine("        #navTransition -> #none.");
        appSb.AppendLine("        #username -> ''.");
        appSb.AppendLine("        #password -> ''.");
        appSb.AppendLine("        #email -> ''.");
        appSb.AppendLine("        #message -> ''.");
        var entryApp = pages.First(p => p.Key.Equals(entryKey, StringComparison.OrdinalIgnoreCase)).Page.AppClassName;
        appSb.AppendLine($"        #isDarkTheme -> {IsDarkThemeFromEntryInit(entryApp)}");
        appSb.AppendLine("    }");
        appSb.AppendLine("]");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> update: msg model: model [");
        appSb.AppendLine("    <protocol: 'mvu-lifecycle'>");
        appSb.AppendLine("    | rawType msgType stack page |");
        appSb.AppendLine("    rawType := msg at: #type.");
        appSb.AppendLine("    msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].");
        appSb.AppendLine("    stack := model at: #stack.");
        appSb.AppendLine("    page := stack at: (stack size).");
        appSb.AppendLine("    ^ msgType match: #{");
        appSb.AppendLine("        #setUsername -> [ model at: #username putImmutable: (msg at: #value) ].");
        appSb.AppendLine("        #setPassword -> [ model at: #password putImmutable: (msg at: #value) ].");
        appSb.AppendLine("        #setEmail -> [ model at: #email putImmutable: (msg at: #value) ].");
        if (!string.IsNullOrEmpty(signKey))
        {
            appSb.AppendLine("        #pushSignUp -> [");
            appSb.AppendLine($"            NavStackChrome withNav: #push model: (model at: #stack putImmutable: (stack addImmutable: #{signKey}))");
            appSb.AppendLine("        ].");
        }
        appSb.AppendLine("        #pop -> [");
        appSb.AppendLine("            (stack size > 1)");
        appSb.AppendLine("                ifTrue: [");
        appSb.AppendLine("                    NavStackChrome withNav: #pop model: (model at: #stack putImmutable: (stack removeAtImmutable: (stack size)))");
        appSb.AppendLine("                ]");
        appSb.AppendLine("                ifFalse: [ model ]");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #login -> [");
        appSb.AppendLine("            | user pass next |");
        appSb.AppendLine($"            ((page asString) = '{loginKey}') ifFalse: [ ^ model ].");
        appSb.AppendLine("            user := (model at: #username) asString.");
        appSb.AppendLine("            pass := (model at: #password) asString.");
        appSb.AppendLine($"            ((user = '{EscapeSt(user)}') and: [ pass = '{EscapeSt(pass)}' ])");
        appSb.AppendLine("                ifTrue: [");
        appSb.AppendLine("                    next := model at: #message putImmutable: ''.");
        appSb.AppendLine("                    next := next at: #password putImmutable: ''.");
        appSb.AppendLine($"                    next := next at: #stack putImmutable: (#( ) addImmutable: #{mainKey}).");
        appSb.AppendLine("                    NavStackChrome withNav: #pop model: next");
        appSb.AppendLine("                ]");
        appSb.AppendLine("                ifFalse: [");
        appSb.AppendLine("                    next := model at: #message putImmutable: 'Login failed'.");
        appSb.AppendLine("                    next at: #password putImmutable: ''");
        appSb.AppendLine("                ]");
        appSb.AppendLine("        ].");
        if (!string.IsNullOrEmpty(signKey))
        {
            appSb.AppendLine("        #signUp -> [");
            appSb.AppendLine("            | user pass mail next |");
            appSb.AppendLine($"            ((page asString) = '{signKey}') ifFalse: [ ^ model ].");
            appSb.AppendLine("            user := (model at: #username) asString.");
            appSb.AppendLine("            pass := (model at: #password) asString.");
            appSb.AppendLine("            mail := (model at: #email) asString.");
            appSb.AppendLine("            ((user size > 0) and: [ (pass size > 0) and: [ mail includesSubstring: '@' ] ])");
            appSb.AppendLine("                ifTrue: [");
            appSb.AppendLine("                    next := model at: #message putImmutable: ''.");
            appSb.AppendLine($"                    next := next at: #stack putImmutable: (#( ) addImmutable: #{mainKey}).");
            appSb.AppendLine("                    NavStackChrome withNav: #pop model: next");
            appSb.AppendLine("                ]");
            appSb.AppendLine("                ifFalse: [ model at: #message putImmutable: 'Sign up failed' ]");
            appSb.AppendLine("        ].");
        }
        appSb.AppendLine("        #logout -> [");
        appSb.AppendLine("            | next |");
        appSb.AppendLine($"            ((page asString) = '{mainKey}') ifFalse: [ ^ model ].");
        appSb.AppendLine("            next := model at: #username putImmutable: ''.");
        appSb.AppendLine("            next := next at: #password putImmutable: ''.");
        appSb.AppendLine("            next := next at: #email putImmutable: ''.");
        appSb.AppendLine("            next := next at: #message putImmutable: ''.");
        appSb.AppendLine($"            next := next at: #stack putImmutable: (#( ) addImmutable: #{loginKey}).");
        appSb.AppendLine("            NavStackChrome withNav: #pop model: next");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #_ -> [ model ]");
        appSb.AppendLine("    }");
        appSb.AppendLine("]");
        appSb.AppendLine();
        appSb.AppendLine($"{shellName} >> view: model dispatch: dispatch [");
        appSb.AppendLine("    <protocol: 'ui-views'>");
        appSb.AppendLine("    | stack page body |");
        appSb.AppendLine("    stack := model at: #stack.");
        appSb.AppendLine("    page := stack at: (stack size).");
        // ifTrue: [ body := ... ] does not assign method temps (block env is a copy).
        appSb.AppendLine("    body := (page asString) match: #{");
        foreach (var p in pages)
            appSb.AppendLine($"        #{p.Key} -> [ {p.Page.AppClassName} new view: model dispatch: dispatch ].");
        appSb.AppendLine($"        #_ -> [ {pages[0].Page.AppClassName} new view: model dispatch: dispatch ]");
        appSb.AppendLine("    }.");
        // Dock the bar and give the page the remaining height so star rows pin footers.
        appSb.AppendLine("    ^ DockPanel new");
        appSb.AppendLine("        spacing: 0;");
        appSb.AppendLine("        fillHeight: true;");
        appSb.AppendLine("        pageKey: page;");
        appSb.AppendLine($"        backgroundColor: '{PageBackground(project)}';");
        appSb.AppendLine($"        userAppTheme: {UserAppThemeExpr};");
        appSb.AppendLine("        add: ((self navBar: model dispatch: dispatch) dock: #top; yourself);");
        appSb.AppendLine("        add: (NavStackChrome applyToScroll: body model: model);");
        appSb.AppendLine("        yourself");
        appSb.AppendLine("]");
        appSb.AppendLine();
        EmitNavBar(appSb, shellName, pages, loginKey, signKey, mainKey, PageBackground(project), TextPrimary(project));

        entryClassName = shellName;
        return true;
    }

    private static void EmitNavBar(
        StringBuilder appSb,
        string shellName,
        List<(MauiPageInfo Page, string Key, string Title)> pages,
        string loginKey,
        string? signKey,
        string mainKey,
        string barBackground,
        string glyph)
    {
        appSb.AppendLine($"{shellName} >> navBar: model dispatch: dispatch [");
        appSb.AppendLine("    <protocol: 'ui-views'>");
        appSb.AppendLine("    | stack page title right |");
        appSb.AppendLine("    stack := model at: #stack.");
        appSb.AppendLine("    page := stack at: (stack size).");
        appSb.AppendLine("    title := Label new");
        appSb.AppendLine("        text: (self pageTitle: page);");
        appSb.AppendLine("        fontSize: 17;");
        appSb.AppendLine("        fontFamily: 'InterSemiBold';");
        appSb.AppendLine($"        color: '{glyph}';");
        appSb.AppendLine("        alignment: #center;");
        appSb.AppendLine("        yourself.");
        appSb.AppendLine("    right := (page asString) match: #{");
        if (!string.IsNullOrEmpty(signKey))
        {
            appSb.AppendLine($"        #{loginKey} -> [");
            appSb.AppendLine("            Label new");
            appSb.AppendLine("                text: 'Sign Up';");
            appSb.AppendLine("                fontSize: 17;");
            appSb.AppendLine("                fontFamily: 'InterRegular';");
            appSb.AppendLine($"                color: '{glyph}';");
            appSb.AppendLine("                dock: #right;");
            appSb.AppendLine("                alignment: #center;");
            appSb.AppendLine("                onTap: [ dispatch value: #pushSignUp ];");
            appSb.AppendLine("                yourself");
            appSb.AppendLine("        ].");
        }
        appSb.AppendLine($"        #{mainKey} -> [");
        appSb.AppendLine("            Label new");
        appSb.AppendLine("                text: 'Logout';");
        appSb.AppendLine("                fontSize: 17;");
        appSb.AppendLine("                fontFamily: 'InterRegular';");
        appSb.AppendLine($"                color: '{glyph}';");
        appSb.AppendLine("                dock: #right;");
        appSb.AppendLine("                alignment: #center;");
        appSb.AppendLine("                onTap: [ dispatch value: #logout ];");
        appSb.AppendLine("                yourself");
        appSb.AppendLine("        ].");
        appSb.AppendLine("        #_ -> [");
        appSb.AppendLine($"            Card new width: 72; height: 44; padding: 0; borderThickness: 0; backgroundColor: '{barBackground}'; dock: #right; yourself");
        appSb.AppendLine("        ]");
        appSb.AppendLine("    }.");
        appSb.AppendLine("    (stack size > 1)");
        appSb.AppendLine("        ifTrue: [");
        appSb.AppendLine("            ^ DockPanel new");
        appSb.AppendLine("                horizontalSpacing: 0;");
        appSb.AppendLine("                verticalSpacing: 0;");
        appSb.AppendLine($"                backgroundColor: '{barBackground}';");
        appSb.AppendLine("                add: (Label new");
        appSb.AppendLine("                    text: '‹';");
        appSb.AppendLine("                    fontSize: 32;");
        appSb.AppendLine($"                    color: '{glyph}';");
        appSb.AppendLine("                    width: 44;");
        appSb.AppendLine("                    alignment: #center;");
        appSb.AppendLine("                    dock: #left;");
        appSb.AppendLine("                    onTap: [ dispatch value: #pop ];");
        appSb.AppendLine("                    yourself);");
        appSb.AppendLine("                add: right;");
        appSb.AppendLine("                add: title;");
        appSb.AppendLine("                yourself");
        appSb.AppendLine("        ]");
        appSb.AppendLine("        ifFalse: [");
        appSb.AppendLine("            ^ DockPanel new");
        appSb.AppendLine("                horizontalSpacing: 0;");
        appSb.AppendLine("                verticalSpacing: 0;");
        appSb.AppendLine($"                backgroundColor: '{barBackground}';");
        appSb.AppendLine($"                add: (Card new width: 16; height: 44; padding: 0; borderThickness: 0; backgroundColor: '{barBackground}'; dock: #left; yourself);");
        appSb.AppendLine("                add: right;");
        appSb.AppendLine("                add: title;");
        appSb.AppendLine("                yourself");
        appSb.AppendLine("        ]");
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

    /// <summary>Shell <c>userAppTheme:</c> follows <c>#isDarkTheme</c> like the pages it hosts.</summary>
    internal const string UserAppThemeExpr =
        "(((model at: #isDarkTheme) == true) ifTrue: [ #dark ] ifFalse: [ #light ])";

    /// <summary>
    /// Hosted pages share the shell model, so the shell copies <c>#isDarkTheme</c> from the
    /// entry page <c>init</c>. Editing that page flag then changes Live without a second copy.
    /// </summary>
    internal static string IsDarkThemeFromEntryInit(string entryAppClassName)
        => $"((({entryAppClassName} new init) at: #isDarkTheme) == true)";

    /// <summary>Light/Dark pair from the app's Colors.xaml tokens, falling back to the MAUI template palette.</summary>
    internal static string ThemeColor(MauiProjectInfo project, string lightKey, string darkKey, string fallbackLight, string fallbackDark)
    {
        var light = project.StyleCatalog is not null && project.StyleCatalog.TryResolveColorToken(lightKey, out var lh)
            ? lh
            : fallbackLight;
        var dark = project.StyleCatalog is not null && project.StyleCatalog.TryResolveColorToken(darkKey, out var dh)
            ? dh
            : fallbackDark;
        return $"{{AppThemeBinding Light={light}, Dark={dark}}}";
    }

    internal static string PageBackground(MauiProjectInfo project)
        => ThemeColor(project, "BackgroundLight", "BackgroundDark", "#F6F5FA", "#0F0E14");

    internal static string TextPrimary(MauiProjectInfo project)
        => ThemeColor(project, "TextPrimaryLight", "TextPrimaryDark", "#17151F", "#F4F2FA");

    internal static string PageKey(string pageName)
    {
        var n = pageName.Trim();
        if (n.EndsWith("Page", StringComparison.OrdinalIgnoreCase))
            n = n[..^4];
        return MauiNaming.ToCamelCase(n);
    }

    private static string PageTitle(string pageName)
    {
        var n = pageName.Trim();
        if (n.EndsWith("Page", StringComparison.OrdinalIgnoreCase))
            n = n[..^4];
        if (n.Equals("main", StringComparison.OrdinalIgnoreCase))
            return "Main Page";
        if (n.Equals("signUp", StringComparison.OrdinalIgnoreCase) || n.Equals("signup", StringComparison.OrdinalIgnoreCase))
            return "Sign Up";
        return string.IsNullOrEmpty(n) ? pageName : char.ToUpperInvariant(n[0]) + n[1..];
    }

    private static (string User, string Pass) ReadDemoCredentials(string mauiRoot)
    {
        var user = "Xamarin";
        var pass = "password";
        try
        {
            foreach (var file in Directory.EnumerateFiles(mauiRoot, "*.cs", SearchOption.AllDirectories))
            {
                var text = File.ReadAllText(file);
                var um = Regex.Match(text, @"Username\s*=\s*""([^""]+)""");
                var pm = Regex.Match(text, @"Password\s*=\s*""([^""]+)""");
                if (um.Success) user = um.Groups[1].Value;
                if (pm.Success) pass = pm.Groups[1].Value;
                if (um.Success || pm.Success)
                    return (user, pass);
            }
        }
        catch
        {
            // best-effort
        }
        return (user, pass);
    }

    private static string EscapeSt(string s) => s.Replace("'", "''");
}
