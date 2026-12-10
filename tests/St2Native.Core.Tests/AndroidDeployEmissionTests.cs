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
        var composePath = Path.Combine(
            dir.Path, "Generated", "DeployProbe", "KotlinAndroid",
            "app", "src", "main", "java", "com", "talkdsl", "generated", "ComposeWidgets.kt");
        var swiftPath = Path.Combine(dir.Path, "Generated", "DeployProbe", "Swift", "DeployProbe.swift");
        var csharpPath = Path.Combine(dir.Path, "Generated", "DeployProbe", "CSharp", "DeployProbe.g.cs");

        var kotlin = File.ReadAllText(kotlinPath);
        var activity = File.ReadAllText(activityPath);
        var compose = File.ReadAllText(composePath);
        var swift = File.ReadAllText(swiftPath);
        var csharp = File.ReadAllText(csharpPath);

        Assert.Contains("fun ssSend(", kotlin, StringComparison.Ordinal);
        Assert.Contains("fun ssAtPut(", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssWidgetProp(", kotlin, StringComparison.Ordinal);
        Assert.Contains("\"group\"", kotlin, StringComparison.Ordinal);
        Assert.Contains("\"isChecked\"", kotlin, StringComparison.Ordinal);
        Assert.Contains("\"rotateCycle\"", kotlin, StringComparison.Ordinal);
        Assert.Contains("\"rotateEvery\"", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssAtPut(", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssSend(page, \"init\")", kotlin, StringComparison.Ordinal);
        Assert.Contains("ssSend(this, \"visible\"", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("ssWidgetProp(this, \"visible\"", kotlin, StringComparison.Ordinal);

        Assert.DoesNotContain(".group(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain(".isChecked(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain(".rotateCycle(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain(".rotateEvery(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain(".atPut(", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("page.init()", kotlin, StringComparison.Ordinal);

        Assert.Contains("horizontalScroll", compose, StringComparison.Ordinal);
        Assert.Contains("contains(\"horizontal\")", compose, StringComparison.Ordinal);
        Assert.Contains("starPool", compose, StringComparison.Ordinal);
        Assert.Contains("ssResolveIdiomValue", kotlin, StringComparison.Ordinal);
        Assert.Contains("smallestScreenWidthDp < 600", activity, StringComparison.Ordinal);

        Assert.Contains("ssWidgetProp(", swift, StringComparison.Ordinal);
        Assert.Contains("\"group\"", swift, StringComparison.Ordinal);
        Assert.Contains("WidgetProp(", csharp, StringComparison.Ordinal);
        Assert.Contains("\"group\"", csharp, StringComparison.Ordinal);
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
    ^ model
]

DeployProbeApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        add: (RadioButton new group: 'AppTheme'; isChecked: true; text: 'Light'; yourself);
        add: (Image new source: 'needle.png'; rotateCycle: #(98 84); rotateEvery: 300; yourself);
        add: (ScrollView new orientation: #horizontal; add: (Label new text: (self visible: model) asString; visible: true; yourself); yourself);
        add: (Grid new columns: 2; columnWidths: '*,500'; add: (Label new text: 'main'; yourself); yourself);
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
