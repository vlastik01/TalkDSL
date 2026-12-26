using St2Native.Core.Migration.Maui;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

/// <summary>
/// Locks the Android installDebug failures from WeatherTwentyOne.
/// A catalog widget prop, an untyped send, and a mutating at:put: must compile as
/// runtime helpers. The Compose host must not nest vertical scrolls or let a fixed
/// grid track push the star column off a phone.
/// </summary>
public class AndroidDeployEmissionTests
{
    [Fact]
    public void Catalog_widget_props_are_known_without_an_emitter_whitelist()
    {
        Assert.True(BuiltInClassCatalog.IsWidgetProp("group:"));
        Assert.True(BuiltInClassCatalog.IsWidgetProp("isChecked:"));
        Assert.True(BuiltInClassCatalog.IsWidgetProp("rotateCycle:"));
        Assert.True(BuiltInClassCatalog.IsWidgetProp("rotateEvery:"));
        Assert.True(BuiltInClassCatalog.IsWidgetProp("fill:"));
        Assert.True(BuiltInClassCatalog.IsWidgetClass("Hamburger"));
        Assert.True(BuiltInClassCatalog.IsWidgetClass("RaisedButton"));
        Assert.True(BuiltInClassCatalog.IsWidgetProp("depth:"));
        Assert.True(BuiltInClassCatalog.IsWidgetFlag("aspectFit"));
        Assert.False(BuiltInClassCatalog.IsWidgetProp("pageFor:"));
        Assert.False(BuiltInClassCatalog.IsWidgetProp("at:put:"));
    }

    [Fact]
    public void Fresh_emit_uses_runtime_helpers_for_the_installDebug_breaks()
    {
        using var dir = TempProject.Create();
        var ws = new SmalltalkWorkspace(dir.Path);
        ws.RebuildAllTargets();

        var kotlinPath = Path.Combine(dir.Path, "Generated", "DeployProbe", "Kotlin", "DeployProbe.kt");
        var activityPath = Path.Combine(
            dir.Path, "Generated", "DeployProbe", "KotlinAndroid",
            "app", "src", "main", "java", "com", "talkdsl", "generated", "MainActivity.kt");
        var factoryPath = Path.Combine(
            dir.Path, "Generated", "DeployProbe", "KotlinAndroid",
            "app", "src", "main", "java", "com", "talkdsl", "generated", "AppFactory.kt");
        var composePath = Path.Combine(
            dir.Path, "Generated", "DeployProbe", "KotlinAndroid",
            "app", "src", "main", "java", "com", "talkdsl", "generated", "ComposeWidgets.kt");
        var swiftPath = Path.Combine(dir.Path, "Generated", "DeployProbe", "Swift", "DeployProbe.swift");
        var csharpPath = Path.Combine(dir.Path, "Generated", "DeployProbe", "CSharp", "DeployProbe.g.cs");

        var kotlin = File.ReadAllText(kotlinPath);
        var activity = File.ReadAllText(activityPath);
        var factory = File.ReadAllText(factoryPath);
        Assert.True(File.Exists(composePath));
        var compose = St2Native.Core.Emitters.KotlinAndroidEmitter.FullComposeWidgetsSource();
        var swift = File.ReadAllText(swiftPath);
        var csharp = File.ReadAllText(csharpPath);
        var swiftRuntime = St2Native.Core.Emitters.SwiftEmitter.FullRuntimeSource();

        // Kotlin 2.x requires explicit lambda parameter type for ComposeView(model, dispatch: Any?).
        Assert.Contains("app.ComposeView(model) { msg: Any? -> store.dispatch(msg) }", activity, StringComparison.Ordinal);
        Assert.DoesNotContain("app.ComposeView(model) { msg -> store.dispatch(msg) }", activity, StringComparison.Ordinal);
        // AppFactory must carry an explicit List<String> type even when 0 MVU apps exist.
        Assert.Contains("val ssAndroidAvailableApps: List<String> =", factory, StringComparison.Ordinal);

        Assert.Contains("fun ssSend(", kotlin, StringComparison.Ordinal);
        Assert.Contains("fun ssIndexOf(", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssIndexOf(", kotlin, StringComparison.Ordinal);
        Assert.Contains("fun ssAtPut(", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssWidgetProp(", kotlin, StringComparison.Ordinal);
        Assert.Contains("\"value\", 15", kotlin, StringComparison.Ordinal);
        Assert.Contains("TalkDSLWidget(\"Slider\")", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssAsCurrency(", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssTryParseFloat(", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssDoubleToIntRatio(", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssNot(", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssNot(", swift, StringComparison.Ordinal);
        // AdaptiveTrigger "Window width: N" — numeric unary must not fall into reflective ssSend.
        Assert.Contains("ssNumRounded(TalkDSLScreen.width)", kotlin, StringComparison.Ordinal);
        // CreateHandlerDemo gallery: `[ :col :group | col := … ]` — lambda / closure params are immutable.
        Assert.Contains("var acc: Any? = acc__arg", kotlin, StringComparison.Ordinal);
        Assert.Contains("var acc: Any? = acc__arg", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("\"rounded\"", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssNumRounded(", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("\"rounded\"", swift, StringComparison.Ordinal);
        Assert.Contains(".fixedSize(horizontal: false, vertical: true)", swiftRuntime, StringComparison.Ordinal);
        Assert.Contains("node.props[\"margin\"]", swiftRuntime, StringComparison.Ordinal);
        Assert.Contains("TalkDSLRuntime.Not(", csharp, StringComparison.Ordinal);
        Assert.DoesNotContain("\"tryParseFloat\"", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("\"asCurrency\"", kotlin, StringComparison.Ordinal);
        Assert.Contains("\"group\"", kotlin, StringComparison.Ordinal);
        Assert.Contains("\"isChecked\"", kotlin, StringComparison.Ordinal);
        Assert.Contains("\"rotateCycle\"", kotlin, StringComparison.Ordinal);
        Assert.Contains("\"rotateEvery\"", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssAtPut(", kotlin, StringComparison.Ordinal);
        Assert.Contains("(page as TalkDSLMVUApp).init()", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("ssSend(page, \"init\")", kotlin, StringComparison.Ordinal);
        Assert.Contains("class TalkDSLClassRef(", kotlin, StringComparison.Ordinal);
        Assert.Contains("target is TalkDSLClassRef", kotlin, StringComparison.Ordinal);
        Assert.Contains("TalkDSLClassRef(\"HomeProbe\") { HomeProbe() }", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("{ HomeProbe }", kotlin, StringComparison.Ordinal);
        Assert.Contains("this.visible(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("ssSend(this, \"visible\"", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("ssWidgetProp(this, \"visible\"", kotlin, StringComparison.Ordinal);

        Assert.DoesNotContain(".group(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain(".isChecked(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain(".rotateCycle(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain(".rotateEvery(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain(".atPut(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("page.init()", kotlin, StringComparison.Ordinal);

        // TabBar selection thumb — wrong package (androidx.compose.animation.*) fails installDebug.
        Assert.Contains("import androidx.compose.animation.core.animateDpAsState", compose, StringComparison.Ordinal);
        Assert.DoesNotContain("import androidx.compose.animation.animateDpAsState", compose, StringComparison.Ordinal);

        // Local asset:// WebView + Blazor WASM asset serving across Android and iOS.
        Assert.Contains("talkdslFetchImageBitmap", compose, StringComparison.Ordinal);
        Assert.Contains("HOST_PARITY: WebViewSource & WebViewLocalAssetWasm", compose, StringComparison.Ordinal);
        Assert.Contains("shouldInterceptRequest", compose, StringComparison.Ordinal);
        Assert.Contains("application/wasm", compose, StringComparison.Ordinal);
        Assert.Contains(".appassets.talkdsl.local", compose, StringComparison.Ordinal);
        Assert.Contains("WebViewLocalAssetWasm", swiftRuntime, StringComparison.Ordinal);
        Assert.Contains("SsAssetSchemeHandler", swiftRuntime, StringComparison.Ordinal);
        Assert.Contains("application/wasm", swiftRuntime, StringComparison.Ordinal);
        var androidBlazorIndex = Path.Combine(
            dir.Path, "Generated", "DeployProbe", "KotlinAndroid",
            "app", "src", "main", "assets", "blazor", "index.html");
        Assert.True(File.Exists(androidBlazorIndex), "Assets/blazor/** must be copied into Android assets/blazor/**.");
        var appBuildGradle = File.ReadAllText(Path.Combine(
            dir.Path, "Generated", "DeployProbe", "KotlinAndroid", "app", "build.gradle.kts"));
        Assert.Contains("ignoreAssetsPattern", appBuildGradle, StringComparison.Ordinal);
        Assert.DoesNotContain("!_*", appBuildGradle, StringComparison.Ordinal);
        // Existing-mode launch identity: Gradle namespace, Kotlin package, and manifest activity must agree.
        Assert.Contains("namespace = \"com.talkdsl.generated\"", appBuildGradle, StringComparison.Ordinal);
        Assert.Contains("applicationId = \"com.talkdsl.", appBuildGradle, StringComparison.Ordinal);
        var manifest = File.ReadAllText(Path.Combine(
            dir.Path, "Generated", "DeployProbe", "KotlinAndroid",
            "app", "src", "main", "AndroidManifest.xml"));
        Assert.Contains("android:name=\"com.talkdsl.generated.MainActivity\"", manifest, StringComparison.Ordinal);
        Assert.Contains("package com.talkdsl.generated", activity, StringComparison.Ordinal);
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Directory.GetCurrentDirectory());
        Assert.NotNull(repo);
        var deployer = File.ReadAllText(Path.Combine(repo!, "src", "TalkDSL.Studio", "Deploy", "NativeDeployer.cs"));
        Assert.Contains("resolve-activity --brief", deployer, StringComparison.Ordinal);
        Assert.Contains("pidof {appId}", deployer, StringComparison.Ordinal);
        Assert.Contains("FindOnDiskSt2NativeCliDll", deployer, StringComparison.Ordinal);
        var iosBlazorIndex = Path.Combine(
            dir.Path, "Generated", "DeployProbe", "SwiftIOS",
            "WebAssets", "blazor", "index.html");
        Assert.True(File.Exists(iosBlazorIndex), "Assets/blazor/** must be copied into SwiftIOS/WebAssets/blazor/**.");
        // fillHeight: / widget props — no Method.invoke; props bag or ssWidgetProp.
        Assert.Contains("if (target is TalkDSLWidget)", kotlin, StringComparison.Ordinal);
        Assert.Contains("target.props[name] = true", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("javaClass", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("getDeclaredField", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("isAccessible", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("java.lang.reflect", kotlin, StringComparison.Ordinal);
        Assert.Contains("fillMaxHeight()", compose, StringComparison.Ordinal);
        Assert.Contains("horizontalScroll", compose, StringComparison.Ordinal);
        // NavigationPage-style VerticalStack + ScrollView must weight the scroll or the body is blank.
        Assert.Contains("hasScrollChild", compose, StringComparison.Ordinal);
        Assert.Contains("child.kind == \"ScrollView\"", compose, StringComparison.Ordinal);
        // DockPanel nav bars wrap height — lastChildFill must not eat the page under fillMaxSize.
        Assert.Contains("fillHeight", compose, StringComparison.Ordinal);
        Assert.Contains("useFillH", compose, StringComparison.Ordinal);
        // Symbol asString must match Live (bare name) so #page1 compares to 'page1'.
        Assert.Contains("is TalkDSLSymbol -> value.name", kotlin, StringComparison.Ordinal);
        // Class-side sends are direct Companion calls — reflection banned.
        Assert.Contains("No reflection", kotlin, StringComparison.Ordinal);
        Assert.Contains("force = true", compose, StringComparison.Ordinal);
        Assert.Contains("PathParser", compose, StringComparison.Ordinal);
        Assert.Contains("\"Slider\" ->", compose, StringComparison.Ordinal);
        Assert.Contains("import androidx.compose.ui.graphics.drawscope.scale", compose, StringComparison.Ordinal);
        Assert.Contains("import androidx.compose.ui.graphics.drawscope.translate", compose, StringComparison.Ordinal);
        Assert.Contains("firstOrNull()", compose, StringComparison.Ordinal);
        Assert.DoesNotContain(".first()", compose, StringComparison.Ordinal);
        Assert.Contains("\"CheckBox\" ->", compose, StringComparison.Ordinal);
        Assert.Contains("\"RadioButton\" ->", compose, StringComparison.Ordinal);
        Assert.Contains("RadioButtonDefaults.colors", compose, StringComparison.Ordinal);
        Assert.Contains("Box(Modifier.align(childAlign))", compose, StringComparison.Ordinal);
        Assert.Contains("\"DatePicker\" -> TalkDSLDatePicker", compose, StringComparison.Ordinal);
        Assert.Contains("\"TimePicker\" -> TalkDSLTimePicker", compose, StringComparison.Ordinal);
        Assert.Contains("android.app.TimePickerDialog", compose, StringComparison.Ordinal);
        Assert.Contains("\"Picker\" -> TalkDSLPicker", compose, StringComparison.Ordinal);
        Assert.Contains("TalkDSLGrid(node, onChanged)", compose, StringComparison.Ordinal);
        Assert.Contains("LocalTalkDSLGridCell", compose, StringComparison.Ordinal);
        Assert.Contains("HOST_PARITY: GridCellDescendants", compose, StringComparison.Ordinal);
        Assert.Contains("RenderGridCellDescendant", compose, StringComparison.Ordinal);
        Assert.Contains("HOST_PARITY: CardAnimateOnTap", compose, StringComparison.Ordinal);
        Assert.Contains("talkdslResolveAnimSpec", compose, StringComparison.Ordinal);
        Assert.Contains("HOST_PARITY: GridStarRowInScroll", compose, StringComparison.Ordinal);
        Assert.Contains("LocalTalkDSLUnboundedHeight", compose, StringComparison.Ordinal);
        Assert.Contains("SsGridView", swiftRuntime, StringComparison.Ordinal);
        Assert.Contains("HOST_PARITY: GridStarRowInScroll", swiftRuntime, StringComparison.Ordinal);
        Assert.Contains("HOST_PARITY: CardAnimateOnTap", swiftRuntime, StringComparison.Ordinal);
        Assert.Contains("struct SsCardTapHost", swiftRuntime, StringComparison.Ordinal);
        Assert.Contains("\"ProgressBar\" ->", compose, StringComparison.Ordinal);
        Assert.Contains("LinearProgressIndicator(", compose, StringComparison.Ordinal);
        Assert.Contains("\"WrapStack\" ->", compose, StringComparison.Ordinal);
        Assert.Contains("PathFillType.EvenOdd", compose, StringComparison.Ordinal);
        Assert.Contains("if (name == \"to\" && args.size == 1 && target is Number)", kotlin, StringComparison.Ordinal);
        Assert.Contains("if (name == \"atRandom\" && args.isEmpty() && target is List<*>)", kotlin, StringComparison.Ordinal);
        Assert.Contains("statusBarStyle = SystemBarStyle.light(", activity, StringComparison.Ordinal);
        Assert.Contains("setSingleChoiceItems", compose, StringComparison.Ordinal);
        Assert.Contains("\"Stepper\" -> TalkDSLStepper", compose, StringComparison.Ordinal);
        Assert.Contains("android.app.DatePickerDialog", compose, StringComparison.Ordinal);
        Assert.Contains("EEEE, MMMM d, yyyy", compose, StringComparison.Ordinal);
        Assert.Contains("\"Hamburger\" ->", compose, StringComparison.Ordinal);
        // RaisedButton: face sinks + shadow fades while held; tap after the spring-back.
        Assert.Contains("\"RaisedButton\" ->", compose, StringComparison.Ordinal);
        Assert.Contains("import androidx.compose.runtime.rememberCoroutineScope", compose, StringComparison.Ordinal);
        Assert.Contains("press.animateTo(0f, tween(pressMs))", compose, StringComparison.Ordinal);
        Assert.Contains("case \"RaisedButton\":", swiftRuntime, StringComparison.Ordinal);
        Assert.Contains("struct SsRaisedButtonStyle: ButtonStyle", swiftRuntime, StringComparison.Ordinal);
        // NavigationPage back chevron is a Label onTap: — must dispatch #pop on Android.
        Assert.Contains("val onTap = node.prop(\"onTap\")", compose, StringComparison.Ordinal);
        Assert.Contains("if (onTap != null) Modifier", compose, StringComparison.Ordinal);
        Assert.Contains("gesturesEnabled = gestures", compose, StringComparison.Ordinal);
        Assert.Contains("awaitEachGesture", compose, StringComparison.Ordinal);
        Assert.Contains("\"DoughnutChart\" ->", compose, StringComparison.Ordinal);
        Assert.Contains("wrapContentHeight()", compose, StringComparison.Ordinal);
        Assert.Contains("contains(\"horizontal\")", compose, StringComparison.Ordinal);
        Assert.Contains("starPool", compose, StringComparison.Ordinal);
        Assert.Contains("ssResolveIdiomValue", kotlin, StringComparison.Ordinal);
        Assert.Contains("smallestScreenWidthDp < 600", activity, StringComparison.Ordinal);
        Assert.Contains("Brush.linearGradient", compose, StringComparison.Ordinal);
        Assert.Contains("backgroundBrushStart", compose, StringComparison.Ordinal);
        Assert.Contains("flexShare", compose, StringComparison.Ordinal);
        // match: arms with `^` become fun(): Any?; last ifTrue:ifFalse: expr must return (LoginNavigation installDebug).
        Assert.Contains("fun(): Any?", kotlin, StringComparison.Ordinal);
        Assert.Contains("return this.withNavModel(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("ssSend(this, \"withNavModel\"", kotlin, StringComparison.Ordinal);

        // Smalltalk nil guards + integer division/modulo must lower to runtime helpers across hosts,
        // not unresolved ssSend(..., "ifNil") / ssSend(..., "\\").
        Assert.Contains("ssIfNil(", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssMod(", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssIntDiv(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("\"ifNil\"", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("\"\\\\\"", kotlin, StringComparison.Ordinal);
        // AbsoluteLayout + non-cancellable AnimChrome slide recovery on Android.
        Assert.Contains("\"AbsoluteLayout\" -> TalkDSLAbsoluteLayout", compose, StringComparison.Ordinal);
        Assert.Contains("HOST_PARITY: AbsoluteLayout Canvas PositionProportional", compose, StringComparison.Ordinal);
        Assert.Contains("withContext(NonCancellable)", compose, StringComparison.Ordinal);
        Assert.Contains("TalkDSLAnimationBus.version(animKey)", compose, StringComparison.Ordinal);
        Assert.Contains("TalkDSLNavPageHost(", compose, StringComparison.Ordinal);
        Assert.Contains("TalkDSLScrollPositions", compose, StringComparison.Ordinal);
        Assert.Contains("TalkDSLNavPageHost(root)", activity, StringComparison.Ordinal);
        Assert.Contains("TalkDSLAnimationBus.flush()", activity, StringComparison.Ordinal);
        // IndicatorView / CarouselView parity with Live TalkDSL:
        // Cmd swipe:to: hooks TalkDSLSwipeBus; proportional carouselDotCount scroll + horizontal bleed.
        Assert.Contains("TalkDSLSwipeHook.handler =", activity, StringComparison.Ordinal);
        Assert.Contains("TalkDSLSwipeBus.flush()", activity, StringComparison.Ordinal);
        Assert.Contains("object TalkDSLSwipeBus", compose, StringComparison.Ordinal);
        Assert.Contains("node.doubleProp(\"carouselDotCount\"", compose, StringComparison.Ordinal);
        Assert.Contains("TalkDSLSwipeBus.latest(animKey)", compose, StringComparison.Ordinal);
        Assert.Contains("node.horizontalBleedMod()", compose, StringComparison.Ordinal);
        // SwipeView reveal distance is the action width in pixels, not a raw 88f.
        Assert.Contains("declaredW.dp.toPx()", compose, StringComparison.Ordinal);
        Assert.Contains("orientation = Orientation.Horizontal", compose, StringComparison.Ordinal);
        Assert.DoesNotContain("coerceIn(-actionW, 0f)", compose, StringComparison.Ordinal);

        Assert.Contains("class TalkDSLClassRef", swift, StringComparison.Ordinal);
        Assert.Contains("func ssNew(", swift, StringComparison.Ordinal);
        Assert.Contains("func ssSend(", swift, StringComparison.Ordinal);
        Assert.Contains("TalkDSLClassRef(\"HomeProbe\") { HomeProbe() }", swift, StringComparison.Ordinal);
        Assert.Contains("ssWidgetProp(", swift, StringComparison.Ordinal);
        Assert.Contains("\"group\"", swift, StringComparison.Ordinal);
        Assert.Contains("ssIfNil(", swift, StringComparison.Ordinal);
        Assert.Contains("ssMod(", swift, StringComparison.Ordinal);
        Assert.Contains("ssIntDiv(", swift, StringComparison.Ordinal);
        Assert.Contains("HOST_PARITY: AbsoluteLayout Canvas PositionProportional", swiftRuntime, StringComparison.Ordinal);
        Assert.Contains("WidgetProp(", csharp, StringComparison.Ordinal);
        Assert.Contains("\"group\"", csharp, StringComparison.Ordinal);
        Assert.Contains("TalkDSLRuntime.IfNil(", csharp, StringComparison.Ordinal);
        Assert.Contains("TalkDSLRuntime.Mod(", csharp, StringComparison.Ordinal);
        Assert.Contains("TalkDSLRuntime.IntDiv(", csharp, StringComparison.Ordinal);
    }

    private sealed class TempProject : IDisposable
    {
        public string Path { get; }

        private TempProject(string path) => Path = path;

        public static TempProject Create()
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "talkdsl-deploy-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            Directory.CreateDirectory(System.IO.Path.Combine(path, "Shared"));
            Directory.CreateDirectory(System.IO.Path.Combine(path, "Projects"));
            File.WriteAllText(System.IO.Path.Combine(path, "Projects", "Projects.st"), """
TalkDSLProject subclass: #DeployProbeProject
    instanceVariableNames: ''
    classVariableNames: ''.

DeployProbeProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'DeployProbe'.
        #entryClass -> #DeployProbeApp.
        #packages -> #( 'App' ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
""");
            Directory.CreateDirectory(System.IO.Path.Combine(path, "Assets", "blazor"));
            File.WriteAllText(System.IO.Path.Combine(path, "Assets", "blazor", "index.html"),
                "<!DOCTYPE html><html><body><div id=\"app\">OK</div></body></html>");
            File.WriteAllText(System.IO.Path.Combine(path, "Shared", "App.st"), """
SmalltalkMVUApp subclass: #HomeProbe
    instanceVariableNames: ''
    classVariableNames: ''.

HomeProbe >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #ready -> true }
]

HomeProbe >> visible: model [
    <protocol: 'mvu-lifecycle'>
    ^ model at: #ready
]

SmalltalkMVUApp subclass: #DeployProbeApp
    instanceVariableNames: ''
    classVariableNames: ''.

DeployProbeApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #route -> #home. #pageModel -> (HomeProbe new init) }
]

DeployProbeApp >> pageFor: route [
    <protocol: 'mvu-lifecycle'>
    ^ HomeProbe new
]

DeployProbeApp >> open: model [
    <protocol: 'mvu-lifecycle'>
    | page |
    page := self pageFor: (model at: #route).
    ^ (model at: #route putImmutable: #home) at: #pageModel putImmutable: (page init)
]

DeployProbeApp >> remember: loc [
    <protocol: 'mvu-lifecycle'>
    | acc |
    acc := #{ #hold -> nil }.
    acc at: #hold put: loc.
    ^ acc
]

DeployProbeApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    ^ msg match: #{
        #login -> [
            | next |
            ((model at: #ok) = true) ifFalse: [ ^ model ].
            ((model at: #ok) = true)
                ifTrue: [
                    next := model.
                    self withNav: #pop model: next
                ]
                ifFalse: [ model ]
        ].
        #_ -> [ model ]
    }
]

DeployProbeApp >> pageClass: name [
    <protocol: 'mvu-lifecycle'>
    ^ name asString match: #{
        'home' -> [ HomeProbe ].
        #_ -> [ nil ]
    }
]

DeployProbeApp >> bounceOffset: model [
    <protocol: 'mvu-lifecycle'>
    | t o half |
    t := ((model at: #absTicks) ifNil: [ 0 ]) + 1.
    o := t \\ 60.
    half := 60 // 2.
    ^ (0.0 + o) / half
]

DeployProbeApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        add: (RadioButton new group: 'AppTheme'; isChecked: true; text: 'Light'; yourself);
        add: (Image new source: 'needle.png'; rotateCycle: #(98 84); rotateEvery: 300; yourself);
        add: (ScrollView new orientation: #horizontal; add: (Label new text: (self visible: model) asString; visible: true; yourself); yourself);
        add: (Grid new columns: 2; columnWidths: '*,500'; add: (Label new text: 'main'; yourself); yourself);
        add: (AbsoluteLayout new minHeight: 280; add: (Label new text: 'Pin'; layoutBounds: '0.5,0.5,AutoSize,AutoSize'; layoutFlags: #positionProportional; yourself); yourself);
        add: (Slider new value: 15; min: 0; max: 100; yourself);
        add: (WebView new source: 'asset://blazor/index.html'; yourself);
        add: (Label new text: (0 asCurrency); yourself);
        add: (Label new text: ('15' tryParseFloat) asString; yourself);
        add: (Label new text: (1.25 doubleToIntRatio: 2) asString; yourself);
        add: (Label new text: (false not) asString; yourself);
        add: (Label new text: ((Screen width rounded) asString); yourself);
        add: (Label new text: ((#(1 2) inject: 0 into: [ :acc :n | acc := acc + n. acc ]) asString); yourself);
        yourself
]
""");
            return new TempProject(path);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                    Directory.Delete(Path, recursive: true);
            }
            catch
            {
                // Best-effort cleanup for temp emit fixtures.
            }
        }
    }
}
