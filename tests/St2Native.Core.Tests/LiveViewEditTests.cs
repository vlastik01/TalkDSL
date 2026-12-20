using Xunit;
using St2Native.Core.Designer;
using St2Native.Core.Interpreter;
using St2Native.Core.Parsing;
using St2Native.Core.Workspace;

namespace St2Native.Core.Tests;

public class LiveViewEditTests
{
    private const string AppSource = """
        SmalltalkMVUApp subclass: #ErrandsApp
            instanceVariableNames: ''
            classVariableNames: ''.

        ErrandsApp >> init [
            <protocol: 'mvu-lifecycle'>
            ^ #{
                #screen -> #list.
                #menuOpen -> false.
                #items -> #( 'Buy milk' )
            }
        ]

        ErrandsApp >> view: model dispatch: dispatch [
            <protocol: 'ui-views'>
            ^ Flyout new
                isOpen: (model at: #menuOpen);
                paneWidth: 260;
                flyout: (self menu: model dispatch: dispatch);
                detail: (self screen: model dispatch: dispatch);
                yourself
        ]

        ErrandsApp >> menu: model dispatch: dispatch [
            <protocol: 'ui-views'>
            ^ Label new text: 'Errands'; yourself
        ]

        ErrandsApp >> screen: model dispatch: dispatch [
            <protocol: 'ui-views'>
            ^ (model at: #screen) match: #{
                #detail -> [ self detailScreen: model dispatch: dispatch ].
                #_ -> [ self listScreen: model dispatch: dispatch ]
            }
        ]

        ErrandsApp >> listScreen: model dispatch: dispatch [
            <protocol: 'ui-views'>
            ^ VerticalStack new
                add: (Button new text: 'Menu'; onTap: [ dispatch value: #toggleMenu ]; yourself);
                add: (Label new text: 'Today'; yourself);
                yourself
        ]

        ErrandsApp >> detailScreen: model dispatch: dispatch [
            <protocol: 'ui-views'>
            ^ Label new text: 'Detail'; yourself
        ]
        """;

    [Fact]
    public void View_round_trips_helper_calls_and_match_screens()
    {
        using var dir = new TempWorkspace(AppSource);
        var parsed = ViewTreeParser.ParseApp(dir.Workspace, "ErrandsApp");
        Assert.True(parsed.Success, parsed.Error);
        Assert.NotNull(parsed.Root);
        var roots = ViewTreeEmitter.CollectMethodRoots("view:dispatch:", parsed.Root!);
        Assert.Contains("menu:dispatch:", roots.Keys);
        Assert.Contains("screen:dispatch:", roots.Keys);
        Assert.Contains("listScreen:dispatch:", roots.Keys);

        var view = ViewTreeEmitter.EmitMethod(
            ViewTreeParser.FindInstanceMethod(dir.Workspace, "ErrandsApp", "view:dispatch:")!,
            roots["view:dispatch:"]);
        Assert.Contains("self menu: model dispatch: dispatch", view);
        Assert.Contains("self screen: model dispatch: dispatch", view);

        var screen = ViewTreeEmitter.EmitMethod(
            ViewTreeParser.FindInstanceMethod(dir.Workspace, "ErrandsApp", "screen:dispatch:")!,
            roots["screen:dispatch:"]);
        Assert.Contains("#detail ->", screen);
        Assert.Contains("self detailScreen: model dispatch: dispatch", screen);
        Assert.Contains("#_ ->", screen);

        var menu = ViewTreeParser.FindByOrigin(parsed.Root, "listScreen:dispatch:", 1);
        Assert.NotNull(menu);
        Assert.Equal("Button", menu!.Kind);
        Assert.Equal("'Menu'", menu.GetProp("text"));
    }

    [Fact]
    public void Interpreter_stamps_the_same_origin_the_designer_uses()
    {
        using var dir = new TempWorkspace(AppSource);
        var app = dir.Workspace.Interpreter.Instantiate("ErrandsApp");
        var model = dir.Workspace.Interpreter.SendMessage(app, "init");
        var view = dir.Workspace.Interpreter.SendMessage(app, "view:dispatch:", model, "dispatch");
        var button = Find(view as StWidgetNode, node =>
            node.Kind == "Button" && Equals(node.Props.GetValueOrDefault("text"), "Menu"));
        Assert.NotNull(button);
        Assert.Equal("listScreen:dispatch:", button!.OriginSelector);
        Assert.Equal(1, button.OriginIndex);
        Assert.Equal("ErrandsApp", button.OriginClass);
    }

    [Fact]
    public void Apply_writes_the_helper_method_and_keeps_the_call()
    {
        using var dir = new TempWorkspace(AppSource);
        var ok = LiveViewEdit.TryApply(
            dir.Workspace,
            "ErrandsApp",
            "listScreen:dispatch:",
            1,
            "Open",
            "",
            "",
            out var error);
        Assert.True(ok, error);
        var text = File.ReadAllText(dir.File);
        Assert.Contains("text: 'Open'", text);
        Assert.Contains("self listScreen: model dispatch: dispatch", text);

        var parsed = ViewTreeParser.ParseApp(dir.Workspace, "ErrandsApp");
        var button = ViewTreeParser.FindByOrigin(parsed.Root!, "listScreen:dispatch:", 1);
        Assert.Equal("'Open'", button?.GetProp("text"));
    }

    [Fact]
    public void Scene_command_names_the_button_message()
    {
        using var dir = new TempWorkspace(AppSource);
        var app = dir.Workspace.Interpreter.Instantiate("ErrandsApp");
        var model = dir.Workspace.Interpreter.SendMessage(app, "init");
        var view = (StWidgetNode)dir.Workspace.Interpreter.SendMessage(app, "view:dispatch:", model, "dispatch")!;
        var json = LiveSceneCodec.ToSceneCommand(view);
        Assert.Contains("\"command\":\"scene\"", json);
        Assert.Contains("\"onTap\":\"toggleMenu\"", json);
        Assert.Contains("\"kind\":\"Button\"", json);
    }

    private static StWidgetNode? Find(StWidgetNode? node, Func<StWidgetNode, bool> match)
    {
        if (node is null) return null;
        if (match(node)) return node;
        foreach (var child in node.Children)
        {
            var found = Find(child, match);
            if (found is not null) return found;
        }
        return null;
    }

    private sealed class TempWorkspace : IDisposable
    {
        public SmalltalkWorkspace Workspace { get; }
        public string File { get; }
        private readonly string _dir;

        public TempWorkspace(string source)
        {
            _dir = Path.Combine(Path.GetTempPath(), "talkdsl-live-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_dir, "Shared"));
            File = Path.Combine(_dir, "Shared", "Errands.st");
            System.IO.File.WriteAllText(File, source);
            Workspace = new SmalltalkWorkspace(_dir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, recursive: true); } catch { /* temp */ }
        }
    }
}
