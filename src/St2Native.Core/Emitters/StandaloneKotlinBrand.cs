using System.Text.RegularExpressions;

namespace St2Native.Core.Emitters;

/// <summary>
/// Post-process Standalone Kotlin so the handoff folder reads like a normal Compose app —
/// no <c>TalkDSL*</c> type names, no Smalltalk/Live commentary, app-owned package.
/// </summary>
internal static class StandaloneKotlinBrand
{
    // Longest keys first so TalkDSLMVUStore wins over TalkDSL / TalkDSLMVUApp over TalkDSL.
    private static readonly (string From, string To)[] TypeRenames =
    [
        ("TalkDSLDevInspector", "DevInspector"),
        ("TalkDSLMVUStore", "MvuStore"),
        ("TalkDSLMVUApp", "MvuApp"),
        ("TalkDSLClassRef", "ClassRef"),
        ("TalkDSLPrimitives", "AppPrimitives"),
        ("TalkDSLFlyoutCompose", "FlyoutCompose"),
        ("TalkDSLFlyout", "FlyoutHost"),
        ("TalkDSLSymbol", "Named"),
        ("TalkDSLWidget", "Widget"),
        ("TalkDSLColor", "ArgbColor"),
        ("TalkDSLTheme", "ThemeState"),
        ("TalkDSLIdiom", "Idiom"),
        ("TalkDSLCmd", "AppCmd"),
        ("TalkDSLSub", "AppSub"),
        ("TalkDSLTaskException", "AppTaskException"),
        ("TalkDSLTask", "AppTask"),
        ("TalkDSLTransition", "ModelTransition"),
        ("TalkDSLHttp", "HttpBridge"),
        ("TalkDSLLauncher", "UrlLauncher"),
        ("TalkDSLAsyncPools", "AsyncPools"),
        ("TalkDSLOption", "Opt"),
        ("TalkDSLResult", "Res"),
        ("TalkDSLAndroid", "AndroidHost"),
        ("TalkDSLAnimationBus", "AnimationBus"),
        ("TalkDSLSwipeBus", "SwipeBus"),
        ("TalkDSLAnimateHook", "AnimateHook"),
        ("TalkDSLSwipeHook", "SwipeHook"),
        ("TalkDSLAnimRetention", "AnimRetention"),
        ("TalkDSLAnimChrome", "AnimChrome"),
        ("TalkDSLSpringOutEasing", "SpringOutEasing"),
        ("TalkDSLSpringInEasing", "SpringInEasing"),
        ("TalkDSLScrollPositions", "ScrollPositions"),
        ("TalkDSLScreen", "ScreenInfo"),
        ("TalkDSLNavPageHost", "NavPageHost"),
        ("TalkDSLViewModelWidgetHost", "ViewModelWidgetHost"),
        ("TalkDSLMvuMsg", "MvuMsg"),
        ("TalkDSLRoot", "AppRoot"),
        ("TalkDSLObject", "AppObject"),
        ("TalkDSLApp", "HostApp"),
        ("LocalTalkDSLOverlayCentered", "LocalOverlayCentered"),
        ("LocalTalkDSLMeasureWrap", "LocalMeasureWrap"),
        ("LocalTalkDSLSwipeAction", "LocalSwipeAction"),
        ("LocalTalkDSLGridCell", "LocalGridCell"),
        ("LocalTalkDSLStatusInset", "LocalStatusInset"),
        ("LocalTalkDSLRootNavHandled", "LocalRootNavHandled"),
        ("LocalTalkDSLPageKey", "LocalPageKey"),
        ("LocalTalkDSLOutgoingPage", "LocalOutgoingPage"),
    ];

    public static string PackageFor(string? projectName)
    {
        var slug = Sanitize(projectName ?? "app");
        return $"com.{slug}.app";
    }

    public static string AppIdFor(string? projectName)
    {
        var slug = Sanitize(projectName ?? "app");
        return $"com.{slug}";
    }

    public static string Scrub(string kotlin, string? projectName = null)
    {
        if (string.IsNullOrEmpty(kotlin))
            return kotlin;

        var s = kotlin;
        foreach (var (from, to) in TypeRenames)
            s = s.Replace(from, to, StringComparison.Ordinal);

        s = ScrubComments(s);

        var pkg = PackageFor(projectName);
        s = Regex.Replace(
            s,
            @"^package\s+com\.talkdsl\.generated\b",
            $"package {pkg}",
            RegexOptions.Multiline);
        // Gradle namespace must follow the scrubbed Kotlin package or `.MainActivity`
        // launches a class that was never compiled into the APK.
        s = Regex.Replace(
            s,
            @"namespace\s*=\s*""com\.talkdsl\.generated""",
            $"namespace = \"{pkg}\"");

        // Drop the sync import unless the engine type is used beyond the import line.
        var engineRefs = Regex.Matches(s, @"\bOfflineSyncEngine\b").Count;
        var hasImport = Regex.IsMatch(s, @"import\s+com\.talkdsl\.sync\.OfflineSyncEngine\b");
        if (hasImport && engineRefs <= 1)
            s = Regex.Replace(s, @"import\s+com\.talkdsl\.sync\.OfflineSyncEngine\s*\r?\n", "");

        s = s.Replace("\"talkdsl-scheduler\"", "\"app-scheduler\"", StringComparison.Ordinal);
        s = s.Replace("\"talkdsl-worker\"", "\"app-worker\"", StringComparison.Ordinal);

        // Identity helper — keep the method, drop the Smalltalk-ish name in Standalone.
        s = Regex.Replace(s, @"\byourself\s*\(\s*\)", "identity()");
        s = Regex.Replace(s, @"\.yourself\b", ".identity");

        return s;
    }

    public static string JavaSourceRelativePath(string? projectName)
    {
        var pkg = PackageFor(projectName);
        return Path.Combine(pkg.Split('.'));
    }

    private static string ScrubComments(string s)
    {
        // Runtime banner
        s = Regex.Replace(
            s,
            @"// =+\s*\n// TalkDSL Kotlin Runtime\s*\n// =+\s*\n",
            "// App runtime helpers\n",
            RegexOptions.Multiline);

        // KDoc that mentions Smalltalk / Live / TalkDSL / MAUI host internals
        s = Regex.Replace(
            s,
            @"/\*\*\s*A Smalltalk class used as a value,[^*]*\*/\s*",
            "/** Named factory for constructing a page/class by reference. */\n",
            RegexOptions.Singleline);

        s = Regex.Replace(
            s,
            @"/\*\*\s*\n\s*\*\s*Live Avalonia[^*]*\*/\s*",
            "",
            RegexOptions.Singleline);

        s = Regex.Replace(
            s,
            @"/\*\*\s*MAUI DeviceIdiom[^*]*\*/\s*",
            "/** Compact-width phone heuristic for layout. */\n",
            RegexOptions.Singleline);

        s = Regex.Replace(
            s,
            @"/\*\*\s*\n\s*\*\s*Mirrors Live TalkDSL[^*]*\*/\s*",
            "",
            RegexOptions.Singleline);

        s = Regex.Replace(
            s,
            @"// Generated by TalkDSL[^\n]*\n",
            "");

        s = Regex.Replace(
            s,
            @"## Generated by TalkDSL[^\n]*\n",
            "## Local SDK path — do not commit.\n");

        // Line comments that still shout Smalltalk / TalkDSL / IR helpers
        s = Regex.Replace(
            s,
            @"^[ \t]*//.*\b(Smalltalk|TalkDSL|st2native|ssSend)\b.*\n",
            "",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);

        return s;
    }

    private static string Sanitize(string name)
    {
        var chars = name.Where(char.IsLetterOrDigit).ToArray();
        var slug = new string(chars).ToLowerInvariant();
        return string.IsNullOrEmpty(slug) ? "app" : slug;
    }
}
