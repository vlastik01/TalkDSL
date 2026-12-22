using Xunit;
using St2Native.Core.Interpreter;
using St2Native.Core.Workspace;

namespace St2Native.Core.Tests;

public class StyleSheetTests
{
    private const string App = """
SmalltalkMVUApp subclass: #StyledApp
    instanceVariableNames: ''
    classVariableNames: ''.

StyledApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ }
]

StyledApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    ^ model
]

StyledApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        add: (self card: 'A');
        add: (self card: 'B');
        add: (Label new text: 'footer'; yourself);
        yourself
]

StyledApp >> card: title [
    <protocol: 'ui-views'>
    ^ Card new
        add: (HorizontalStack new
            add: (Label new text: title; yourself);
            add: (RaisedButton new text: '+'; yourself);
            add: (RaisedButton new text: '-'; styleClass: #danger; yourself);
            yourself);
        add: (RaisedButton new text: 'outer'; width: 99; yourself);
        yourself
]

StyledApp >> styles [
    <protocol: 'ui-styles'>
    ^ StyleSheet new
        rule: 'RaisedButton.danger' set: #{ #backgroundColor -> '#E53935'. #width -> 70 };
        rule: 'RaisedButton' set: #{ #width -> 60. #depth -> 6 };
        rule: 'Card RaisedButton' set: #{ #fontSize -> 22 };
        rule: 'HorizontalStack > RaisedButton' set: #{ #bold -> true };
        rule: 'card: Label' set: #{ #alignment -> #end };
        rule: 'VerticalStack > *:last' set: #{ #fontSize -> 11 };
        rule: 'Card:first' set: #{ #backgroundColor -> '#EEEEEE' };
        yourself
]
""";

    private static StWidgetNode Render(out SmalltalkWorkspace workspace, out string dir)
    {
        dir = Path.Combine(Path.GetTempPath(), "talkdsl-styles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Shared"));
        File.WriteAllText(Path.Combine(dir, "Shared", "Styled.st"), App);
        workspace = new SmalltalkWorkspace(dir);
        var interp = workspace.Interpreter;
        var app = interp.Evaluate("StyledApp new");
        var model = interp.SendMessage(app, "init");
        var root = (StWidgetNode)interp.SendMessage(app, "view:dispatch:", model, interp.Evaluate("[:m | m]"))!;
        interp.ApplyStyles(app, root);
        return root;
    }

    private static StWidgetNode Button(StWidgetNode card, string text)
        => Flatten(card).First(n => n.Kind == "RaisedButton" && Equals(n.Props.GetValueOrDefault("text"), text));

    private static IEnumerable<StWidgetNode> Flatten(StWidgetNode n)
        => new[] { n }.Concat(n.Children.SelectMany(Flatten));

    private static int Int(StWidgetNode n, string key) => Convert.ToInt32(n.Props[key]);

    [Fact]
    public void Rules_match_by_kind_ancestor_child_class_method_and_position()
    {
        var root = Render(out _, out var dir);
        try
        {
            var cardA = root.Children[0];
            var cardB = root.Children[1];
            var footer = root.Children[2];

            var plus = Button(cardA, "+");
            Assert.Equal(60, Int(plus, "width"));
            Assert.Equal(6, Int(plus, "depth"));
            Assert.Equal(22, Int(plus, "fontSize"));
            Assert.Equal(true, plus.Props["bold"]);
            Assert.False(plus.Props.ContainsKey("backgroundColor"));

            var minus = Button(cardA, "-");
            Assert.Equal("#E53935", minus.Props["backgroundColor"]);
            Assert.Equal(70, Int(minus, "width"));
            Assert.Equal("RaisedButton.danger", minus.StyleSources["backgroundColor"]);

            var outer = Button(cardA, "outer");
            Assert.Equal(99, Int(outer, "width"));
            Assert.False(outer.StyleSources.ContainsKey("width"));
            Assert.Equal(22, Int(outer, "fontSize"));
            Assert.False(outer.Props.ContainsKey("bold"));

            Assert.Equal(new StSymbol("end"), Flatten(cardB).First(n => n.Kind == "Label").Props["alignment"]);
            Assert.False(footer.Props.ContainsKey("alignment"));
            Assert.Equal(11, Int(footer, "fontSize"));

            Assert.Equal("#EEEEEE", cardA.Props["backgroundColor"]);
            Assert.False(cardB.Props.ContainsKey("backgroundColor"));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Native_targets_still_build_when_the_app_has_styles()
    {
        Render(out var workspace, out var dir);
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "Projects"));
            File.WriteAllText(Path.Combine(dir, "Projects", "Projects.st"), """
                TalkDSLProject subclass: #StyledProject
                    instanceVariableNames: ''
                    classVariableNames: ''.
                StyledProject class >> spec [
                    <protocol: 'project-spec'>
                    ^ #{ #name -> 'Styled'. #entryClass -> #StyledApp. #packages -> #( 'App' ). #targets -> #( #swift #kotlin #csharpDesktop ). #excludeProtocols -> #( 'tests' 'project-spec' ). #interopLibraries -> #( ). #assets -> #( ) }
                ]
                """);
            var ws = new SmalltalkWorkspace(dir);
            ws.RebuildAllTargets();
            var generated = Directory.GetFiles(Path.Combine(dir, "Generated"), "*.*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".swift") || f.EndsWith(".kt") || f.EndsWith(".cs"))
                .ToList();
            Assert.NotEmpty(generated);
            var offenders = generated.Where(f => File.ReadAllText(f).Contains("StyleSheet", StringComparison.Ordinal)).ToList();
            Assert.Empty(offenders);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Editing_a_styled_value_changes_that_rule_only()
    {
        Render(out var workspace, out var dir);
        try
        {
            Assert.True(St2Native.Core.Designer.LiveWidgetSource.TrySetStyleRule(
                workspace, "StyledApp", "Card RaisedButton", "fontSize", "30", out var error), error);
            Assert.True(St2Native.Core.Designer.LiveWidgetSource.TrySetStyleRule(
                workspace, "StyledApp", "RaisedButton.danger", "backgroundColor", "#112233", out error), error);
            var text = File.ReadAllText(Path.Combine(dir, "Shared", "Styled.st"));
            Assert.Contains("rule: 'Card RaisedButton' set: #{ #fontSize -> 30 };", text);
            Assert.Contains("rule: 'RaisedButton.danger' set: #{ #backgroundColor -> '#112233'. #width -> 70 };", text);
            Assert.Contains("rule: 'VerticalStack > *:last' set: #{ #fontSize -> 11 };", text);

            Assert.False(St2Native.Core.Designer.LiveWidgetSource.TrySetStyleRule(
                workspace, "StyledApp", "Card RaisedButton", "depth", "3", out error));
            Assert.Contains("Could not find #depth", error);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("Card RaisedButton", 0, 2)]
    [InlineData("RaisedButton.danger:first", 2, 1)]
    [InlineData("counterCard: > Label:nth(2)", 2, 1)]
    [InlineData("*", 0, 0)]
    public void Specificity_counts_classes_positions_and_methods_before_kinds(string selector, int high, int low)
        => Assert.Equal((high, low), StStyleSelector.Parse(selector).Specificity);

    [Fact]
    public void A_bad_selector_says_where_it_stopped()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => StStyleSelector.Parse("Card %Button"));
        Assert.Contains("%Button", ex.Message);
    }
}
