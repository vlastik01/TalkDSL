using St2Native.Core.Interpreter;
using St2Native.Core.Parsing;
using Xunit;

namespace St2Native.Core.Tests;

public class SmalltalkDebuggerTests
{
    [Fact]
    public void FormatValuePretty_indents_dictionaries_and_long_arrays()
    {
        var model = new Dictionary<object, object?>
        {
            [new StSymbol("status")] = "Popup closed",
            [new StSymbol("items")] = new List<object?> { "Welcome", "End of line", "one", "two", "three" }
        };

        var text = SmalltalkInterpreter.FormatValuePretty(model);

        Assert.StartsWith("#{", text);
        Assert.Contains("\n  #status -> 'Popup closed'.", text);
        Assert.Contains("#items -> #(", text);
        Assert.Contains("\n    'Welcome'", text);
        Assert.Contains("\n    'three'", text);
    }

    [Fact]
    public void LineBreakpoints_pause_on_each_selected_line_and_skip_the_rest()
    {
        const string source = """
            Object subclass: #Demo
                instanceVariableNames: ''
                classVariableNames: ''.

            Demo >> run [
                | a |
                a := 1.
                a := 2.
                a := 3.
                ^ a
            ]
            """;

        var (interp, method) = Load(source);
        var line1 = LineContaining(method, "a := 1");
        var line3 = LineContaining(method, "a := 3");
        interp.Debugger.ToggleBreakpoint(SmalltalkDebugger.MakeLineBreakpointKey("Demo", "run", false, line1));
        interp.Debugger.ToggleBreakpoint(SmalltalkDebugger.MakeLineBreakpointKey("Demo", "run", false, line3));

        var pauses = Run(() =>
        {
            var demo = interp.Evaluate("Demo new");
            interp.SendMessage(demo, "run");
        }, interp.Debugger);

        Assert.Equal(new[] { "a := 1", "a := 3" }, pauses);
    }

    [Fact]
    public void CascadeLineBreakpoints_pause_on_each_marked_part()
    {
        const string source = """
            Object subclass: #Demo
                instanceVariableNames: ''
                classVariableNames: ''.

            Demo >> touch: n [
                ^ n
            ]

            Demo >> build [
                self touch: 1;
                    touch: 2;
                    touch: 3
            ]
            """;

        var parsed = new SmalltalkParser().ParseSource(source, "App.st");
        var interp = new SmalltalkInterpreter(Path.GetTempPath(), parsed.Classes, parsed.Methods);
        var build = interp.Evaluate("Demo new");
        var buildMethod = parsed.Methods.Single(m => m.Selector == "build");
        interp.Debugger.ToggleBreakpoint(
            SmalltalkDebugger.MakeLineBreakpointKey("Demo", "build", false, LineContaining(buildMethod.RawSource, "touch: 2")));
        interp.Debugger.ToggleBreakpoint(
            SmalltalkDebugger.MakeLineBreakpointKey("Demo", "build", false, LineContaining(buildMethod.RawSource, "touch: 3")));

        var pauses = Run(() => interp.SendMessage(build, "build"), interp.Debugger);

        Assert.Equal(new[] { "touch: 2", "touch: 3" }, pauses);
    }

    [Fact]
    public void StepInto_skips_built_in_methods_and_stops_on_user_statements()
    {
        const string source = """
            Object subclass: #Demo
                instanceVariableNames: ''
                classVariableNames: ''.

            Demo >> run [
                self helper.
                ^ 2
            ]
            """;

        var parsed = new SmalltalkParser().ParseSource(source, "App.st");
        parsed.Methods.Add(new St2Native.Core.Ast.MethodNode
        {
            ClassName = "Demo",
            Selector = "helper",
            BodySource = "^ 1",
            RawSource = "Demo >> helper [\n    ^ 1\n]",
            FilePath = "<built-in>",
            StartLine = 1
        });
        var interp = new SmalltalkInterpreter(Path.GetTempPath(), parsed.Classes, parsed.Methods);
        var demo = interp.Evaluate("Demo new");

        var pauses = new List<string>();
        interp.Debugger.IsInteractiveAttached = true;
        interp.Debugger.Paused += snap =>
        {
            pauses.Add(snap.CurrentStatement.Trim());
            interp.Debugger.Resume(DebugStepAction.StepInto);
        };
        interp.Debugger.ArmStepInto();
        interp.SendMessage(demo, "run");

        Assert.Equal(new[] { "self helper", "^ 2" }, pauses);
    }

    [Fact]
    public void AsyncWorker_does_not_inherit_an_active_step()
    {
        var interp = new SmalltalkInterpreter(Path.GetTempPath(), [], []);
        string? reason = null;
        interp.Debugger.IsInteractiveAttached = true;
        interp.Debugger.Paused += snap =>
        {
            reason = snap.Reason;
            interp.Debugger.Resume(DebugStepAction.Continue);
        };
        interp.Debugger.ArmStepInto();
        using (interp.Debugger.BeginAsyncContext("Cmd run"))
            interp.Evaluate("1 + 1");

        Assert.Null(reason);
    }

    [Fact]
    public void Pause_uses_the_host_wait_hook_instead_of_blocking()
    {
        var interp = new SmalltalkInterpreter(Path.GetTempPath(), [], []);
        var waited = 0;
        interp.Debugger.IsInteractiveAttached = true;
        interp.Debugger.WaitForResume = (gate, _) =>
        {
            waited++;
            gate.Set();
        };
        interp.Debugger.ArmStepInto();
        interp.Evaluate("1 + 1");

        Assert.Equal(1, waited);
    }

    [Fact]
    public void DebugIt_steps_workspace_statements()
    {
        var interp = new SmalltalkInterpreter(Path.GetTempPath(), [], []);
        var pauses = new List<string>();
        interp.Debugger.IsInteractiveAttached = true;
        interp.Debugger.Paused += snap =>
        {
            pauses.Add(snap.CurrentStatement.Trim());
            interp.Debugger.Resume(DebugStepAction.Continue);
        };
        interp.Debugger.ArmStepInto();
        interp.Evaluate("1 + 1.\n2 + 2");

        Assert.Equal(new[] { "1 + 1" }, pauses);
    }

    [Fact]
    public void CommentBracket_does_not_swallow_the_next_method()
    {
        const string source = """
            Demo >> one [
                " comment with [ bracket "
                ^ 1
            ]

            Demo >> two [
                ^ 2
            ]
            """;

        var methods = new SmalltalkParser().ParseSource(source, "App.st").Methods;
        Assert.Equal(2, methods.Count);
        Assert.Contains("^ 1", methods[0].BodySource);
        Assert.DoesNotContain("two", methods[0].BodySource);
        Assert.Equal("two", methods[1].Selector);
    }

    private static (SmalltalkInterpreter Interp, string RawSource) Load(string source)
    {
        var parsed = new SmalltalkParser().ParseSource(source, "App.st");
        var interp = new SmalltalkInterpreter(Path.GetTempPath(), parsed.Classes, parsed.Methods);
        var raw = parsed.Methods.Single(m => m.Selector == "run").RawSource;
        return (interp, raw);
    }

    private static List<string> Run(Action body, SmalltalkDebugger dbg)
    {
        var pauses = new List<string>();
        dbg.IsInteractiveAttached = true;
        dbg.Paused += snap =>
        {
            pauses.Add(snap.CurrentStatement.Trim());
            dbg.Resume(DebugStepAction.Continue);
        };
        body();
        return pauses;
    }

    private static int LineContaining(string raw, string text)
    {
        var lines = raw.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].Contains(text, StringComparison.Ordinal))
                return i + 1;
        }

        throw new InvalidOperationException($"Line not found: {text}");
    }
}
