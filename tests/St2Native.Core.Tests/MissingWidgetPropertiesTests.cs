using St2Native.Core.Ast;
using St2Native.Core.Emitters;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class MissingWidgetPropertiesTests
{
    private static readonly ClassNode App = new() { Name = "DemoApp", SuperclassName = "SmalltalkMVUApp" };

    private const string ViewMethod = """
        DemoApp >> view: model dispatch: dispatch [
            <protocol: 'ui-views'>
            | row |
            row := HorizontalStack new spacing: 8; yourself.
            ^ VerticalStack new
                add: row;
                add: (RaisedButton new
                    text: '+';
                    depth: 6;
                    blabla: 3;
                    onTap: [ dispatch value: #increment ];
                    yourself);
                add: (Label new txt: 'hello'; yourself);
                yourself
        ]
        """;

    [Fact]
    public void Find_reports_unknown_property_sends_with_hierarchy_and_suggestion()
    {
        var missing = MissingWidgetProperties.Find(ViewMethod, [App], [], repoRoot: null);

        var blabla = Assert.Single(missing, m => m.Selector == "blabla:");
        Assert.Equal("RaisedButton", blabla.ReceiverClass);
        Assert.Equal(["RaisedButton", "View"], blabla.Hierarchy);

        var txt = Assert.Single(missing, m => m.Selector == "txt:");
        Assert.Equal("Label", txt.ReceiverClass);
        Assert.Equal("text:", txt.DidYouMean);

        Assert.DoesNotContain(missing, m => m.Selector is "depth:" or "text:" or "spacing:" or "onTap:");
    }

    [Fact]
    public void Find_follows_helper_methods_that_return_a_widget()
    {
        var helper = new MethodNode
        {
            ClassName = "DemoApp",
            Selector = "plusButton",
            BodySource = "    ^ RaisedButton new text: '+'; yourself"
        };
        const string source = """
            DemoApp >> view: model dispatch: dispatch [
                ^ VerticalStack new add: (self plusButton blabla: 3); yourself
            ]
            """;

        var missing = MissingWidgetProperties.Find(source, [App], [helper], repoRoot: null);
        var blabla = Assert.Single(missing);
        Assert.Equal("RaisedButton", blabla.ReceiverClass);
    }

    [Fact]
    public void Find_accepts_a_property_defined_by_a_source_method()
    {
        var defined = new MethodNode
        {
            ClassName = "RaisedButton",
            Selector = "blabla:",
            BodySource = "    <primitive: #widgetProp>\n    ^ self"
        };
        var missing = MissingWidgetProperties.Find(ViewMethod, [App], [defined], repoRoot: null);
        Assert.DoesNotContain(missing, m => m.Selector == "blabla:");
    }

    [Fact]
    public void Source_property_methods_are_emitted_as_widget_props_on_every_host()
    {
        var property = new MethodNode
        {
            ClassName = "RaisedButton",
            Selector = "blabla:",
            BodySource = "    <protocol: 'properties'>\n    <primitive: #widgetProp>\n    ^ self"
        };
        var view = new MethodNode
        {
            ClassName = "DemoApp",
            Selector = "view:dispatch:",
            Parameters = ["model", "dispatch"],
            Protocol = "ui-views",
            BodySource = "    ^ RaisedButton new text: '+'; blabla: 3; yourself"
        };
        var init = new MethodNode { ClassName = "DemoApp", Selector = "init", BodySource = "    ^ #{ }" };
        var update = new MethodNode
        {
            ClassName = "DemoApp",
            Selector = "update:model:",
            Parameters = ["msg", "model"],
            BodySource = "    ^ model"
        };
        var app = new ClassNode { Name = "DemoApp", SuperclassName = "SmalltalkMVUApp" };
        var classes = new List<ClassNode> { app };
        var methods = new List<MethodNode> { init, update, view, property };
        var mapper = SelectorMapper.LoadFromDirectory(Path.GetTempPath());

        var swift = new SwiftEmitter(mapper).Emit(classes, methods);
        Assert.Contains("ssWidgetProp(", swift, StringComparison.Ordinal);
        Assert.Contains("\"blabla\"", swift, StringComparison.Ordinal);

        var kotlin = new KotlinEmitter(mapper).Emit(classes, methods);
        Assert.Contains("ssWidgetProp(", kotlin, StringComparison.Ordinal);
        Assert.Contains("\"blabla\"", kotlin, StringComparison.Ordinal);

        var desktop = new CSharpDesktopEmitter(mapper).Emit(classes, methods);
        Assert.Contains("WidgetProp(", desktop, StringComparison.Ordinal);
        Assert.Contains("\"blabla\"", desktop, StringComparison.Ordinal);
    }
}
