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
        Assert.DoesNotContain("SmallSharpDevInspector", kotlin, StringComparison.Ordinal);
        Assert.DoesNotContain("#line ", csharp, StringComparison.Ordinal);
        Assert.DoesNotContain("st2native", csharp, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("#line ", desktop, StringComparison.Ordinal);
        Assert.DoesNotContain("// Smalltalk:", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("// Smalltalk:", csharp, StringComparison.Ordinal);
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
SmallSharpProject subclass: #CounterMobileProject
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
