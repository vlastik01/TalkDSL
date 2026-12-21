using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class SelectorBrowserTests
{
    [Theory]
    [InlineData("allConditionOn:", "allConditionOn:")]
    [InlineData("#allConditionOn:", "allConditionOn:")]
    [InlineData("Foo>>allConditionOn:", "allConditionOn:")]
    [InlineData("allConditionOn: model", "allConditionOn:")]
    [InlineData("at: key put: value", "at:put:")]
    [InlineData("isOn", "isOn")]
    [InlineData("==", "==")]
    public void NormalizeSelector_accepts_common_forms(string raw, string expected)
        => Assert.Equal(expected, SelectorBrowser.NormalizeSelector(raw));

    [Fact]
    public void ResolveSelector_uses_selection_or_token_under_caret()
    {
        const string text = "    allOk := self allConditionOn: model.";
        var fromSelection = SelectorBrowser.ResolveSelector(text, "allConditionOn:", 0);
        Assert.Equal("allConditionOn:", fromSelection);

        var caretOnSelector = text.IndexOf("allConditionOn:", StringComparison.Ordinal) + 3;
        var fromCaret = SelectorBrowser.ResolveSelector(text, null, caretOnSelector);
        Assert.Equal("allConditionOn:", fromCaret);
    }

    [Fact]
    public void ResolveClassName_finds_built_in_class_under_caret_or_selection()
    {
        const string text = "        add: (RaisedButton new text: '+'; yourself);";
        var caret = text.IndexOf("RaisedButton", StringComparison.Ordinal) + 4;
        Assert.Equal("RaisedButton", SelectorBrowser.ResolveClassName(null, text, null, caret));
        Assert.Equal("RaisedButton", SelectorBrowser.ResolveClassName(null, text, "RaisedButton", 0));

        var onSelector = text.IndexOf("text:", StringComparison.Ordinal) + 1;
        Assert.Null(SelectorBrowser.ResolveClassName(null, text, null, onSelector));
        Assert.Null(SelectorBrowser.ResolveClassName(null, "NoSuchWidget new", null, 2));
    }

    [Fact]
    public void FindImplementors_and_Senders_scan_workspace_methods()
    {
        var dir = Path.Combine(Path.GetTempPath(), "sel-browse-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "Sample.st"), """
                Object subclass: #Sample
                    instanceVariableNames: ''
                    classVariableNames: ''.

                Sample >> allConditionOn: model [
                    ^ true
                ]

                Sample >> view: model dispatch: dispatch [
                    | allOk |
                    allOk := self allConditionOn: model.
                    ^ allOk
                ]

                Sample >> other [
                    ^ self isOn: true
                ]
                """);

            var ws = new SmalltalkWorkspace(dir);
            var implementors = SelectorBrowser.FindImplementors(ws, "allConditionOn:");
            Assert.Contains(implementors, m => m.ClassName == "Sample" && m.Selector == "allConditionOn:");

            var senders = SelectorBrowser.FindSenders(ws, "allConditionOn:");
            Assert.Contains(senders, m => m.ClassName == "Sample" && m.Selector == "view:dispatch:");
            Assert.DoesNotContain(senders, m => m.Selector == "allConditionOn:");
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* temp cleanup */ }
        }
    }
}
