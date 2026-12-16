using St2Native.Core.Emitters;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class NativeEmissionModeTests
{
    [Fact]
    public void Existing_mode_keeps_source_maps_and_banners()
    {
        using var dir = TempProject.Create();
        var ws = new SmalltalkWorkspace(dir.Path) { EmissionMode = NativeEmissionMode.Existing };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        var swift = ws.EmitSwift();
        var kotlin = ws.EmitKotlin();
        var csharp = ws.EmitCSharp();

        Assert.Contains("#sourceLocation", swift, StringComparison.Ordinal);
        Assert.Contains("st2native", swift, StringComparison.Ordinal);
        Assert.Contains("// Source:", kotlin, StringComparison.Ordinal);
        Assert.Contains("st2native", kotlin, StringComparison.Ordinal);
        Assert.Contains("#line ", csharp, StringComparison.Ordinal);
        Assert.Contains("st2native", csharp, StringComparison.Ordinal);
    }

    [Fact]
    public void PureNative_mode_strips_source_maps_and_st2native_banners()
    {
        using var dir = TempProject.Create();
        var ws = new SmalltalkWorkspace(dir.Path) { EmissionMode = NativeEmissionMode.PureNative };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        var swift = ws.EmitSwift();
        var kotlin = ws.EmitKotlin();
        var csharp = ws.EmitCSharp();
        var desktop = ws.EmitCSharpDesktop();

        Assert.DoesNotContain("#sourceLocation", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("st2native", swift, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("// Source:", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("st2native", kotlin, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("TalkDSLDevInspector", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("#line ", csharp, StringComparison.Ordinal);
        Assert.DoesNotContain("st2native", csharp, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("#line ", desktop, StringComparison.Ordinal);
        Assert.DoesNotContain("// Smalltalk:", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("// Smalltalk:", csharp, StringComparison.Ordinal);
        Assert.Contains("TalkDSLSymbol(\"increment\")", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("sealed class Msg", kotlin, StringComparison.Ordinal);
    }

    [Fact]
    public void PureNative_and_Release_keep_explicit_nil_return_after_early_returns()
    {
        using var dir = TempProject.CreateWithNavAnimHelper();
        foreach (var mode in new[] { NativeEmissionMode.PureNative, NativeEmissionMode.Release })
        {
            var ws = new SmalltalkWorkspace(dir.Path) { EmissionMode = mode };
            ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
            var kotlin = ws.EmitKotlin();
            // Early-return helpers ending in `^ nil` must still emit a final return for Kotlin.
            Assert.Contains("fun navAnimFor", kotlin, StringComparison.Ordinal);
            var idx = kotlin.IndexOf("fun navAnimFor", StringComparison.Ordinal);
            var slice = kotlin.Substring(idx, Math.Min(500, kotlin.Length - idx));
            Assert.Contains("return null", slice, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Release_mode_emits_msg_objects_without_source_maps()
    {
        using var dir = TempProject.Create();
        var ws = new SmalltalkWorkspace(dir.Path) { EmissionMode = NativeEmissionMode.Release };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        var swift = ws.EmitSwift();
        var kotlin = ws.EmitKotlin();
        var csharp = ws.EmitCSharp();

        Assert.DoesNotContain("#sourceLocation", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("// Source:", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("#line ", csharp, StringComparison.Ordinal);
        Assert.DoesNotContain("TalkDSLDevInspector", kotlin, StringComparison.Ordinal);

        Assert.Contains("sealed class Msg", kotlin, StringComparison.Ordinal);
        Assert.Contains("data object Increment", kotlin, StringComparison.Ordinal);
        Assert.Contains("Msg.Increment", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("TalkDSLSymbol(\"increment\")", kotlin, StringComparison.Ordinal);
        Assert.Contains("TalkDSLSymbol(\"count\")", kotlin, StringComparison.Ordinal);

        Assert.Contains("enum Msg", swift, StringComparison.Ordinal);
        Assert.Contains("case increment", swift, StringComparison.Ordinal);
        Assert.Contains("Msg.increment", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("TalkDSLSymbol(\"increment\")", swift, StringComparison.Ordinal);

        Assert.Contains("class Msg", csharp, StringComparison.Ordinal);
        Assert.Contains("Msg.Increment", csharp, StringComparison.Ordinal);
        Assert.DoesNotContain("new TalkDSLSymbol(\"increment\")", csharp, StringComparison.Ordinal);
        Assert.Contains("new TalkDSLSymbol(\"count\")", csharp, StringComparison.Ordinal);
    }

    [Fact]
    public void Standalone_mode_emits_typed_model_and_compose_view()
    {
        using var dir = TempProject.Create();
        var ws = new SmalltalkWorkspace(dir.Path) { EmissionMode = NativeEmissionMode.Standalone };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        var kotlin = ws.EmitKotlin();

        Assert.DoesNotContain("// Source:", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("TalkDSLDevInspector", kotlin, StringComparison.Ordinal);

        // Brand scrub — handoff Kotlin must not look like a TalkDSL IR dump.
        Assert.DoesNotContain("TalkDSL", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("Smalltalk", kotlin, StringComparison.Ordinal);
        Assert.Contains("package com.countermobileapp.app", kotlin, StringComparison.Ordinal);
        Assert.Contains("class ClassRef(", kotlin, StringComparison.Ordinal);
        Assert.Contains("open class MvuApp", kotlin, StringComparison.Ordinal);
        Assert.Contains("Named factory for constructing", kotlin, StringComparison.Ordinal);

        Assert.Contains("data class CounterAppModel(", kotlin, StringComparison.Ordinal);
        Assert.Contains("val count:", kotlin, StringComparison.Ordinal);
        Assert.Contains("sealed class Msg", kotlin, StringComparison.Ordinal);
        Assert.Contains("data object Increment", kotlin, StringComparison.Ordinal);
        Assert.Contains("Msg.Increment", kotlin, StringComparison.Ordinal);

        // Handoff Kotlin must not ship Java reflection (former ssSend Companion / Method lookup).
        Assert.DoesNotContain("javaClass", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("getDeclaredField", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("isAccessible", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("java.lang.reflect", kotlin, StringComparison.Ordinal);

        // Typed model access + copy (not ssAt / ssAtPutImmutable on model keys).
        Assert.Contains("(model as CounterAppModel).count", kotlin, StringComparison.Ordinal);
        Assert.Contains(".copy(count =", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("ssAt(model, Named(\"count\"))", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("ssAt(model, TalkDSLSymbol(\"count\"))", kotlin, StringComparison.Ordinal);

        // Direct Compose view for Counter's VerticalStack + Label cascade.
        Assert.Contains("override fun usesComposeView(): Boolean = true", kotlin, StringComparison.Ordinal);
        Assert.Contains("override fun ComposeView", kotlin, StringComparison.Ordinal);
        Assert.Contains("Column(", kotlin, StringComparison.Ordinal);
        Assert.Contains("Text(text =", kotlin, StringComparison.Ordinal);
    }

    [Fact]
    public void Standalone_mode_emits_compose_buttons_for_rich_counter_view()
    {
        using var dir = TempProject.CreateWithButtons();
        var ws = new SmalltalkWorkspace(dir.Path) { EmissionMode = NativeEmissionMode.Standalone };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        var kotlin = ws.EmitKotlin();

        Assert.Contains("Button(onClick", kotlin, StringComparison.Ordinal);
        Assert.Contains("d(Msg.Increment)", kotlin, StringComparison.Ordinal);
        Assert.Contains("d(Msg.Decrement)", kotlin, StringComparison.Ordinal);
        Assert.Contains("Row(", kotlin, StringComparison.Ordinal);
        Assert.Contains("m.count.toString()", kotlin, StringComparison.Ordinal);
    }

    [Fact]
    public void Standalone_mode_emits_typed_swift_model_and_swiftui_view()
    {
        using var dir = TempProject.Create();
        var ws = new SmalltalkWorkspace(dir.Path) { EmissionMode = NativeEmissionMode.Standalone };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        var swift = ws.EmitSwift();

        Assert.DoesNotContain("#sourceLocation", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("TalkDSL", swift, StringComparison.Ordinal);
        Assert.Contains("struct CounterAppModel", swift, StringComparison.Ordinal);
        Assert.Contains("enum Msg", swift, StringComparison.Ordinal);
        Assert.Contains("case increment", swift, StringComparison.Ordinal);
        Assert.Contains("VStack(", swift, StringComparison.Ordinal);
        Assert.Contains("func ssIsEmpty(", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("Mirror(", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("perform(Selector", swift, StringComparison.Ordinal);
        Assert.Contains("// ===== Runtime.swift =====", swift, StringComparison.Ordinal);
        Assert.Contains("// ===== Msg.swift =====", swift, StringComparison.Ordinal);
    }

    [Fact]
    public void Standalone_Swift_ViewModel_architecture_emits_observable_object()
    {
        using var dir = TempProject.CreateWithButtons();
        var ws = new SmalltalkWorkspace(dir.Path)
        {
            EmissionMode = NativeEmissionMode.Standalone,
            StandaloneArchitecture = StandaloneArchitecture.ViewModel
        };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        ws.RebuildAllTargets();

        var swiftRoot = System.IO.Path.Combine(dir.Path, "Generated", "CounterMobileApp", "Swift");
        Assert.True(File.Exists(System.IO.Path.Combine(swiftRoot, "Runtime.swift")));
        Assert.False(File.Exists(System.IO.Path.Combine(swiftRoot, "Msg.swift")));
        Assert.True(File.Exists(System.IO.Path.Combine(swiftRoot, "internal", "Msg.swift")));
        Assert.True(File.Exists(System.IO.Path.Combine(swiftRoot, "model", "CounterAppModel.swift")));
        Assert.True(File.Exists(System.IO.Path.Combine(swiftRoot, "CounterAppViewModel.swift")));

        var vm = File.ReadAllText(System.IO.Path.Combine(swiftRoot, "CounterAppViewModel.swift"));
        Assert.Contains("ObservableObject", vm, StringComparison.Ordinal);
        Assert.Contains("func onIncrement()", vm, StringComparison.Ordinal);
        Assert.Contains("struct CounterAppScreen", vm, StringComparison.Ordinal);
        Assert.Contains("vm.onIncrement()", vm, StringComparison.Ordinal);
    }

    [Fact]
    public void Standalone_Swift_Udf_architecture_emits_reducer_and_dispatch()
    {
        using var dir = TempProject.CreateWithButtons();
        var ws = new SmalltalkWorkspace(dir.Path)
        {
            EmissionMode = NativeEmissionMode.Standalone,
            StandaloneArchitecture = StandaloneArchitecture.UdfReducer
        };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        var swift = ws.EmitSwift();

        Assert.Contains("Architecture: UDF reducer", swift, StringComparison.Ordinal);
        Assert.Contains("typealias CounterAppAction = Msg", swift, StringComparison.Ordinal);
        Assert.Contains("func counterAppReduce(", swift, StringComparison.Ordinal);
        Assert.Contains("func dispatch(_ action: CounterAppAction)", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("TalkDSL", swift, StringComparison.Ordinal);
    }

    [Fact]
    public void Standalone_mode_writes_multi_file_kotlin_package()
    {
        using var dir = TempProject.CreateWithButtons();
        var ws = new SmalltalkWorkspace(dir.Path)
        {
            EmissionMode = NativeEmissionMode.Standalone,
            StandaloneArchitecture = StandaloneArchitecture.ViewModel
        };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        ws.RebuildAllTargets();

        var kotlinRoot = System.IO.Path.Combine(dir.Path, "Generated", "CounterMobileApp", "Kotlin");
        Assert.True(File.Exists(System.IO.Path.Combine(kotlinRoot, "Runtime.kt")));
        Assert.False(File.Exists(System.IO.Path.Combine(kotlinRoot, "Msg.kt")),
            "ViewModel mode must not expose Msg.kt at package root");
        Assert.True(File.Exists(System.IO.Path.Combine(kotlinRoot, "internal", "Msg.kt")));
        Assert.True(File.Exists(System.IO.Path.Combine(kotlinRoot, "model", "CounterAppModel.kt")));
        Assert.True(File.Exists(System.IO.Path.Combine(kotlinRoot, "CounterApp.kt")));
        Assert.True(File.Exists(System.IO.Path.Combine(kotlinRoot, "CounterAppViewModel.kt")));
        Assert.False(File.Exists(System.IO.Path.Combine(kotlinRoot, "CounterMobileApp.kt")),
            "Monolith project kt should not be written in Standalone multi-file mode");

        var msg = File.ReadAllText(System.IO.Path.Combine(kotlinRoot, "internal", "Msg.kt"));
        Assert.Contains("internal sealed class Msg", msg, StringComparison.Ordinal);

        var vm = File.ReadAllText(System.IO.Path.Combine(kotlinRoot, "CounterAppViewModel.kt"));
        Assert.Contains("class CounterAppViewModel", vm, StringComparison.Ordinal);
        Assert.Contains("fun CounterAppScreen", vm, StringComparison.Ordinal);
        Assert.Contains("fun onIncrement()", vm, StringComparison.Ordinal);
        Assert.Contains("vm.onIncrement()", vm, StringComparison.Ordinal);
        Assert.DoesNotContain("sealed class Msg", vm, StringComparison.Ordinal);
        Assert.DoesNotContain("fun dispatch(", vm, StringComparison.Ordinal);
        Assert.DoesNotContain("d(Msg.", vm, StringComparison.Ordinal);

        var androidModel = System.IO.Path.Combine(
            dir.Path, "Generated", "CounterMobileApp", "KotlinAndroid",
            "app", "src", "main", "java", "com", "countermobileapp", "app",
            "model", "CounterAppModel.kt");
        Assert.True(File.Exists(androidModel));
    }

    [Fact]
    public void Standalone_ViewModel_architecture_emits_viewmodel_and_screen()
    {
        using var dir = TempProject.CreateWithButtons();
        var ws = new SmalltalkWorkspace(dir.Path)
        {
            EmissionMode = NativeEmissionMode.Standalone,
            StandaloneArchitecture = StandaloneArchitecture.ViewModel
        };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        var kotlin = ws.EmitKotlin();

        Assert.Contains("Architecture: ViewModel + StateFlow", kotlin, StringComparison.Ordinal);
        Assert.Contains("class CounterAppViewModel : ViewModel()", kotlin, StringComparison.Ordinal);
        Assert.Contains("val uiState: StateFlow<CounterAppModel>", kotlin, StringComparison.Ordinal);
        Assert.Contains("fun onIncrement()", kotlin, StringComparison.Ordinal);
        Assert.Contains("vm.onIncrement()", kotlin, StringComparison.Ordinal);
        Assert.Contains("fun CounterAppScreen(", kotlin, StringComparison.Ordinal);
        Assert.Contains("collectAsState()", kotlin, StringComparison.Ordinal);
        Assert.Contains("internal sealed class Msg", kotlin, StringComparison.Ordinal);
        Assert.Contains("// ===== internal/Msg.kt =====", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("// ===== Msg.kt =====", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("TalkDSL", kotlin, StringComparison.Ordinal);
    }

    [Fact]
    public void Standalone_Udf_architecture_emits_reducer_and_dispatch()
    {
        using var dir = TempProject.CreateWithButtons();
        var ws = new SmalltalkWorkspace(dir.Path)
        {
            EmissionMode = NativeEmissionMode.Standalone,
            StandaloneArchitecture = StandaloneArchitecture.UdfReducer
        };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        var kotlin = ws.EmitKotlin();

        Assert.Contains("Architecture: UDF reducer", kotlin, StringComparison.Ordinal);
        Assert.Contains("typealias CounterAppAction = Msg", kotlin, StringComparison.Ordinal);
        Assert.Contains("fun counterAppReduce(", kotlin, StringComparison.Ordinal);
        Assert.Contains("fun dispatch(action: CounterAppAction)", kotlin, StringComparison.Ordinal);
        Assert.Contains("fun CounterAppScreen(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("TalkDSL", kotlin, StringComparison.Ordinal);
    }

    [Fact]
    public void Standalone_mode_works_for_arbitrary_project_with_payload_msgs()
    {
        // Not Counter/Teaser-specific — any MVU workspace with typed dict messages.
        using var dir = TempProject.CreateNamed("AcmeBank", "LedgerApp", """
SmalltalkMVUApp subclass: #LedgerApp
    instanceVariableNames: ''
    classVariableNames: ''.

LedgerApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #tab -> #home. #query -> '' }
]

LedgerApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    ^ msg match: #{
        #setQuery -> [ model at: #query putImmutable: ((msg at: #value) asString) ].
        #selectTab -> [ model at: #tab putImmutable: (msg at: #value) ].
        #goHome -> [ model at: #tab putImmutable: #home ].
        #_ -> [ model ]
    }
]

LedgerApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        add: (Button new
            text: 'Search';
            onTap: [ dispatch value: #{ #type -> #setQuery. #value -> 'cash' } ];
            yourself);
        yourself
]
""");
        var ws = new SmalltalkWorkspace(dir.Path) { EmissionMode = NativeEmissionMode.Standalone };
        ws.ActiveProject = ws.DiscoveredProjects.FirstOrDefault();
        var kotlin = ws.EmitKotlin();

        Assert.Contains("package com.acmebank.app", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("TalkDSL", kotlin, StringComparison.Ordinal);
        Assert.Contains("data class LedgerAppModel(", kotlin, StringComparison.Ordinal);
        Assert.Contains("data class SetQuery(", kotlin, StringComparison.Ordinal);
        Assert.Contains("data class SelectTab(", kotlin, StringComparison.Ordinal);
        Assert.Contains("data object GoHome", kotlin, StringComparison.Ordinal);
        Assert.Contains("Msg.SetQuery(value =", kotlin, StringComparison.Ordinal);
        Assert.Contains("(model as LedgerAppModel).copy(query =", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssMsgAt(", kotlin, StringComparison.Ordinal);

        ws.RebuildAllTargets();
        var androidMain = System.IO.Path.Combine(
            dir.Path, "Generated", "AcmeBank", "KotlinAndroid",
            "app", "src", "main", "java", "com", "acmebank", "app", "MainActivity.kt");
        Assert.True(File.Exists(androidMain), "Standalone Android host must land under com/<project>/app");
        var mainText = File.ReadAllText(androidMain);
        Assert.Contains("package com.acmebank.app", mainText, StringComparison.Ordinal);
        Assert.DoesNotContain("com.talkdsl.generated", mainText, StringComparison.Ordinal);
        var stale = System.IO.Path.Combine(
            dir.Path, "Generated", "AcmeBank", "KotlinAndroid",
            "app", "src", "main", "java", "com", "talkdsl");
        Assert.False(Directory.Exists(stale), "Stale com.talkdsl package tree must be cleared");
    }

    private sealed class TempProject : IDisposable
    {
        public string Path { get; }

        private TempProject(string path) => Path = path;

        public static TempProject Create()
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "talkdsl-emit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            Directory.CreateDirectory(System.IO.Path.Combine(path, "Shared"));
            Directory.CreateDirectory(System.IO.Path.Combine(path, "Projects"));
            File.WriteAllText(System.IO.Path.Combine(path, "Projects", "Projects.st"), """
TalkDSLProject subclass: #CounterMobileProject
    instanceVariableNames: ''
    classVariableNames: ''.

CounterMobileProject class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> 'CounterMobileApp'.
        #entryClass -> #CounterApp.
        #packages -> #( 'App' ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
""");
            File.WriteAllText(System.IO.Path.Combine(path, "Shared", "App.st"), """
SmalltalkMVUApp subclass: #CounterApp
    instanceVariableNames: ''
    classVariableNames: ''.

CounterApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #count -> 0. #step -> 1 }
]

CounterApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | count step |
    count := model at: #count.
    step := model at: #step.
    (msg == #increment) ifTrue: [ ^ model at: #count putImmutable: (count + step) ].
    ^ model
]

CounterApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        add: (Label new text: (model at: #count) asString; yourself);
        yourself
]
""");
            return new TempProject(path);
        }

        public static TempProject CreateWithNavAnimHelper()
        {
            var dir = Create();
            File.AppendAllText(System.IO.Path.Combine(dir.Path, "Shared", "App.st"), """

CounterApp >> navAnimFor: model [
    <protocol: 'helpers'>
    | t |
    t := (model at: #navTransition) asString.
    (t = 'push') ifTrue: [ ^ #{ #kind -> #slideInFromRight. #ms -> 320 } ].
    (t = 'pop') ifTrue: [ ^ #{ #kind -> #slideInFromLeft. #ms -> 320 } ].
    ^ nil
]
""");
            return dir;
        }

        public static TempProject CreateWithButtons()
        {
            var dir = Create();
            File.WriteAllText(System.IO.Path.Combine(dir.Path, "Shared", "App.st"), """
SmalltalkMVUApp subclass: #CounterApp
    instanceVariableNames: ''
    classVariableNames: ''.

CounterApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #count -> 0. #step -> 1 }
]

CounterApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | count step |
    count := model at: #count.
    step := model at: #step.
    (msg == #increment) ifTrue: [ ^ model at: #count putImmutable: (count + step) ].
    (msg == #decrement) ifTrue: [ ^ model at: #count putImmutable: (count - step) ].
    ^ model
]

CounterApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        spacing: 16;
        padding: 24;
        add: (Label new text: ('Count: ', (model at: #count) asString); fontSize: 28; bold; yourself);
        add: (HorizontalStack new
            spacing: 20;
            add: (Button new text: '-'; onTap: [ dispatch value: #decrement ]; yourself);
            add: (Button new text: '+'; onTap: [ dispatch value: #increment ]; yourself);
            yourself);
        yourself
]
""");
            return dir;
        }

        public static TempProject CreateNamed(string projectName, string entryClass, string appSource)
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "talkdsl-emit-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            Directory.CreateDirectory(System.IO.Path.Combine(path, "Shared"));
            Directory.CreateDirectory(System.IO.Path.Combine(path, "Projects"));
            File.WriteAllText(System.IO.Path.Combine(path, "Projects", "Projects.st"), $$"""
TalkDSLProject subclass: #{{entryClass}}Project
    instanceVariableNames: ''
    classVariableNames: ''.

{{entryClass}}Project class >> spec [
    <protocol: 'project-spec'>
    ^ #{
        #name -> '{{projectName}}'.
        #entryClass -> #{{entryClass}}.
        #packages -> #( 'App' ).
        #targets -> #( #swift #kotlin #csharp #csharpDesktop ).
        #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
        #interopLibraries -> #( ).
        #assets -> #( )
    }
]
""");
            File.WriteAllText(System.IO.Path.Combine(path, "Shared", "App.st"), appSource);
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
