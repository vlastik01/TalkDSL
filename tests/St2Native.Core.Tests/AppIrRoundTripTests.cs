using St2Native.Core.AppIr;
using St2Native.Core.AppIrBridge;
using St2Native.Core.Parsing;
using Xunit;
using Xunit.Abstractions;

namespace St2Native.Core.Tests;

public class AppIrRoundTripTests(ITestOutputHelper output)
{
    public static TheoryData<string> ProjectRoots => new()
    {
        "tutorials/Errands",
        "SampleApp",
        "MauiSamples/TaskCounterMaui/TaskCounterMaui-TalkDSL",
        "MauiSamples/SimpleFlyoutMaui/SimpleFlyoutMaui-TalkDSL",
        "MauiSamples/FlyoutShellMaui/FlyoutShellMaui-TalkDSL",
        "MauiSamples/AgeSignals/AgeSignals-TalkDSL",
        "MauiSamples/BehaviorsEffectsMaui/BehaviorsEffectsMaui-TalkDSL",
        "MauiSamples/SampleMAUI/SampleMAUI-TalkDSL",
        "MauiSamples/MauiSamples-TalkDSL",
    };

    [Theory]
    [MemberData(nameof(ProjectRoots))]
    public void Lift_json_print_is_lossless(string relativeRoot)
    {
        var root = Path.Combine(RepoRoot(), relativeRoot);
        if (!Directory.Exists(root)) return;

        var doc = TalkDslToAppIr.LiftProject(root, out var report);
        output.WriteLine($"{relativeRoot}: {report.StructuredMethods}/{report.Methods} methods structured, {report.RawActions} raw action(s), {report.RawExpressions} raw expr(s)");
        foreach (var note in report.Notes) output.WriteLine("  " + note);

        Assert.DoesNotContain(AppIrDocumentValidator.Validate(doc), d => d.IsError);

        var json = AppIrJson.Serialize(doc);
        var reloaded = AppIrJson.Deserialize(json);
        Assert.Equal(json, AppIrJson.Serialize(reloaded));

        foreach (var file in reloaded.Files)
        {
            var original = File.ReadAllText(Path.Combine(root, file.Path));
            var printed = AppIrToTalkDsl.PrintFile(file, reloaded);
            AssertSameProgram(file.Path, original, printed);
        }
    }

    [Theory]
    [MemberData(nameof(ProjectRoots))]
    public void Lifting_printed_output_is_a_fixed_point(string relativeRoot)
    {
        var root = Path.Combine(RepoRoot(), relativeRoot);
        if (!Directory.Exists(root)) return;

        var doc = TalkDslToAppIr.LiftProject(root, out _);
        var printed = doc.Files.Select(f => (f.Path, AppIrToTalkDsl.PrintFile(f, doc))).ToList();
        var relifted = TalkDslToAppIr.LiftSources(printed, out _);
        var reprinted = relifted.Files.Select(f => (f.Path, AppIrToTalkDsl.PrintFile(f, relifted))).ToList();
        Assert.Equal(printed, reprinted);
    }

    [Fact]
    public void Errands_app_lifts_into_state_actions_and_views()
    {
        var root = Path.Combine(RepoRoot(), "tutorials/Errands");
        var doc = TalkDslToAppIr.LiftProject(root, out _);

        Assert.NotNull(doc.App);
        Assert.Equal("ErrandsApp", doc.App!.ClassName);
        Assert.NotEmpty(doc.App.State);
        Assert.NotNull(doc.App.Update);
        var toggle = doc.App.Update!.Actions.Single(a => a.Name == "toggleMenu");
        Assert.Equal("chain", toggle.Body.Style);
        Assert.IsType<AppIrToggleOp>(Assert.Single(toggle.Body.Ops));
        Assert.Contains(doc.App.Views, v => v.Name == "view:dispatch:");
    }

    [Fact]
    public void TaskCounter_sequence_and_guarded_actions_are_structured()
    {
        var root = Path.Combine(RepoRoot(), "MauiSamples/TaskCounterMaui/TaskCounterMaui-TalkDSL");
        if (!Directory.Exists(root)) return;
        var doc = TalkDslToAppIr.LiftProject(root, out _);
        var actions = doc.App!.Update!.Actions.ToDictionary(a => a.Name);

        var reset = actions["reset"].Body;
        Assert.Equal("sequence", reset.Style);
        Assert.All(reset.Ops, op => Assert.IsType<AppIrSetOp>(op));

        var addTask = Assert.IsType<AppIrWhenOp>(Assert.Single(actions["addTask"].Body.Ops));
        Assert.Equal("sequence", addTask.Else.Style);
        Assert.IsType<AppIrAddOp>(addTask.Else.Ops[0]);

        var fetch = Assert.Single(actions["fetchQuote"].Body.Ops.OfType<AppIrEffectOp>());
        Assert.Equal(new[] { "io.talkdsl.http.Get" }, fetch.Primitives);
    }

    [Fact]
    public void Edited_state_and_action_print_into_talkdsl()
    {
        var source = """
            SmalltalkMVUApp subclass: #CounterApp
                instanceVariableNames: ''
                classVariableNames: ''.

            CounterApp >> init [
                ^ #{ #count -> 0 }
            ]

            CounterApp >> update: msg model: model [
                | rawType msgType |
                rawType := msg at: #type.
                msgType := (rawType == nil) ifTrue: [ msg ] ifFalse: [ rawType ].
                ^ msgType match: #{
                    #increment -> [ model at: #count putImmutable: ((model at: #count) + 1) ].
                    #_ -> [ model ]
                }
            ]
            """;
        var doc = TalkDslToAppIr.LiftSources(new[] { ("Shared/Counter.st", source) }, out var report);
        Assert.Equal(2, report.StructuredMethods);

        doc.App!.State.Add(new AppIrField { Name = "step", Type = "Int64", Initial = new AppIrLiteralExpr { Type = "int", Value = "5" } });
        doc.App.Update!.Actions.Add(new AppIrAction
        {
            Name = "reset",
            Body = new AppIrOpBlock { Ops = { new AppIrSetOp { Field = "count", Value = new AppIrLiteralExpr { Type = "int", Value = "0" } } } }
        });

        var printed = AppIrToTalkDsl.PrintFile(doc.Files[0], doc);
        Assert.Contains("#step -> 5", printed);
        Assert.Contains("#reset -> [ model at: #count putImmutable: 0 ]", printed);
        Assert.DoesNotContain(AppIrDocumentValidator.Validate(doc), d => d.IsError);

        var (classes, methods) = new SmalltalkParser().ParseSource(printed);
        Assert.Single(classes);
        Assert.Equal(2, methods.Count);
    }

    [Fact]
    public void Validator_reports_unknown_fields_and_bad_types()
    {
        var doc = new AppIrDocument
        {
            App = new AppIrApp
            {
                ClassName = "XApp",
                State = { new AppIrField { Name = "a", Type = "object" } },
                Update = new AppIrUpdate
                {
                    Actions = { new AppIrAction { Name = "go", Body = new AppIrOpBlock { Ops = { new AppIrToggleOp { Field = "b" } } } } }
                }
            }
        };
        var diags = AppIrDocumentValidator.Validate(doc);
        Assert.Contains(diags, d => d.Code == "APPIR012" && d.IsError);
        Assert.Contains(diags, d => d.Code == "APPIR023");
    }

    [Theory]
    [InlineData("^ a foo: b bar baz: (c + d) qux")]
    [InlineData("| x | x := Label new text: 'it''s'; fill; add: (Box new); yourself. ^ x")]
    [InlineData("^ #( 1 -2 3.5 #a b 'c' $d ( nested ) true nil )")]
    [InlineData("^ #{ #a -> 1. #b -> [ :v | dispatch value: #{ #type -> #set. #value -> v } ] }")]
    [InlineData("^ 3 - -4 max: 2 ; yourself")]
    [InlineData("^ (x ifTrue: [ 1 ] ifFalse: [ 2 ]) , 'tail'")]
    public void Syntax_print_round_trips(string source)
    {
        Assert.True(StSyntax.TryParseBody(source, out var body, out var error), error);
        var printed = StSyntax.PrintStatements(body!.Temporaries, body.Statements, 0);
        Assert.True(StSyntax.TryParseBody(printed, out var reparsed, out error), error + "\n" + printed);
        Assert.Equal(StSyntax.Dump(body), StSyntax.Dump(reparsed!));
    }

    [Fact]
    public void Every_repo_method_body_parses_and_prints_back()
    {
        var repo = RepoRoot();
        var failures = new List<string>();
        int total = 0;
        foreach (var file in Directory.EnumerateFiles(repo, "*.st", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(repo, file).Replace('\\', '/');
            if (rel.Contains("/Generated/") || rel.StartsWith("docs/archive/") || rel.Contains("/bin/") || rel.Contains("/obj/") || rel.Split('/').Any(p => p.StartsWith('.')))
                continue;
            foreach (var method in new SmalltalkParser().ParseFile(file).Methods)
            {
                total++;
                var inner = TalkDslToAppIr.MethodInner(method.RawSource);
                StxBody? body = null;
                string? error = "no body";
                if (inner is null || !StSyntax.TryParseBody(inner, out body, out error))
                {
                    failures.Add($"{rel}:{method.StartLine} {method.Selector}: parse ({error}) near: {Near(inner, error)}");
                    continue;
                }
                var printed = StSyntax.PrintStatements(body!.Temporaries, body.Statements, 1);
                if (!StSyntax.TryParseBody(printed, out var reparsed, out _) || StSyntax.Dump(reparsed!) != StSyntax.Dump(body with { Pragmas = Array.Empty<string>(), HasComments = false }))
                    failures.Add($"{rel}:{method.StartLine} {method.Selector}: print");
            }
        }
        output.WriteLine($"{total} methods, {failures.Count} failures");
        foreach (var f in failures.Take(40)) output.WriteLine("  " + f);
        // Unparseable bodies stay raw in AppIr (lossless); printing a parsed body must never change it.
        var printFailures = failures.Where(f => f.EndsWith(": print", StringComparison.Ordinal)).ToList();
        Assert.True(printFailures.Count == 0, string.Join("\n", printFailures));
        Assert.True(failures.Count * 100 < total, $"{failures.Count}/{total} method bodies failed:\n" + string.Join("\n", failures.Take(40)));
    }

    private static string Near(string? text, string? error)
    {
        var m = System.Text.RegularExpressions.Regex.Match(error ?? string.Empty, @"at (\d+)");
        if (text is null || !m.Success) return string.Empty;
        var at = Math.Min(int.Parse(m.Groups[1].Value), text.Length);
        var start = Math.Max(0, at - 60);
        return text[start..Math.Min(text.Length, at + 30)].Replace('\n', ' ');
    }

    private static void AssertSameProgram(string path, string original, string printed)
    {
        var parser = new SmalltalkParser();
        var (origClasses, origMethods) = parser.ParseSource(original, path);
        var (newClasses, newMethods) = parser.ParseSource(printed, path);

        Assert.Equal(
            origClasses.Select(c => $"{c.SuperclassName}>{c.Name}[{string.Join(" ", c.InstanceVariables)}|{string.Join(" ", c.ClassVariables)}]"),
            newClasses.Select(c => $"{c.SuperclassName}>{c.Name}[{string.Join(" ", c.InstanceVariables)}|{string.Join(" ", c.ClassVariables)}]"));
        Assert.Equal(
            origMethods.Select(m => $"{m.ClassName}{(m.IsClassSide ? " class" : "")}>>{m.Selector} {m.Protocol}"),
            newMethods.Select(m => $"{m.ClassName}{(m.IsClassSide ? " class" : "")}>>{m.Selector} {m.Protocol}"));

        for (int i = 0; i < origMethods.Count; i++)
        {
            if (origMethods[i].RawSource == newMethods[i].RawSource) continue;
            Assert.True(StSyntax.TryParseBody(TalkDslToAppIr.MethodInner(origMethods[i].RawSource)!, out var a, out _), $"{path} {origMethods[i].Selector}");
            Assert.True(StSyntax.TryParseBody(TalkDslToAppIr.MethodInner(newMethods[i].RawSource)!, out var b, out _), $"{path} {newMethods[i].Selector} (printed)\n{newMethods[i].RawSource}");
            Assert.Equal(StSyntax.Dump(a!), StSyntax.Dump(b!));
        }
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TalkDSL.sln")))
                return dir.FullName;
        }
        throw new InvalidOperationException("TalkDSL.sln not found above " + AppContext.BaseDirectory);
    }
}
