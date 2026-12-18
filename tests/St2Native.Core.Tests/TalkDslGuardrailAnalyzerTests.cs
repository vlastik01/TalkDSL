using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using St2Native.Core.Analyzers;
using St2Native.Core.Ast;
using St2Native.Core.Emitters;
using St2Native.Core.Parsing;
using TalkDSL.Analyzers;
using Xunit;

namespace St2Native.Core.Tests;

public class TalkDslGuardrailAnalyzerTests
{
    private const string MarkerPreamble = """
#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace TalkDSL.TestHarness;

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
internal sealed class TalkDslRenderAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
internal sealed class TalkDslUpdateAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
internal sealed class TalkDslPureAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
internal sealed class TalkDslPrimitiveAttribute : Attribute
{
    public bool IsPure { get; set; }
}

internal static class TestPrimitives
{
    [TalkDslPrimitive(IsPure = true)]
    public static int FormatCount(int x) => x * 2;

    [TalkDslPrimitive(IsPure = false)]
    public static string FetchRemote(string url) => url;
}

internal sealed class LocalWidgetBuilder
{
    public string Title { get; set; } = "";
    public string[] Items { get; } = new string[2];
}

public sealed class ExternalModel
{
    public int Count { get; set; }
}

internal static class GlobalState
{
    public static int SharedCount;
}
""";

    [Fact]
    public async Task TDSL001_flags_reflection_dynamic_activator_and_unregistered_external_calls()
    {
        var code = MarkerPreamble + """
public sealed class BadClosedWorld
{
    [TalkDslUpdate]
    public object? Update(dynamic payload)
    {
        var m = typeof(string).GetMethod("Trim");
        var inst = Activator.CreateInstance(typeof(string));
        var txt = File.ReadAllText("secret.txt");
        return payload.Foo() ?? m ?? inst ?? txt;
    }
}
""";
        var result = await TalkDslAnalyzerRunner.AnalyzeCSharpAsync(code);
        Assert.Empty(result.CompilerErrors);

        var tdsl001 = result.AnalyzerDiagnostics
            .Where(d => d.Id == TalkDslDiagnostics.ClosedWorldId)
            .ToList();

        Assert.Contains(tdsl001, d => d.GetMessage().Contains("dynamic", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(tdsl001, d => d.GetMessage().Contains("System.Type.GetMethod", StringComparison.Ordinal));
        Assert.Contains(tdsl001, d => d.GetMessage().Contains("System.Activator.CreateInstance", StringComparison.Ordinal));
        Assert.Contains(tdsl001, d => d.GetMessage().Contains("File.ReadAllText", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TDSL001_still_checks_user_classes_whose_name_starts_with_AppIr()
    {
        var code = MarkerPreamble + """
public sealed class AppIrFoo
{
    [TalkDslUpdate]
    public object? Update()
    {
        return Activator.CreateInstance(typeof(string));
    }
}
""";
        var result = await TalkDslAnalyzerRunner.AnalyzeCSharpAsync(code);
        Assert.Empty(result.CompilerErrors);
        Assert.Contains(result.AnalyzerDiagnostics, d =>
            d.Id == TalkDslDiagnostics.ClosedWorldId &&
            d.GetMessage().Contains("System.Activator.CreateInstance", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TDSL001_allows_closed_world_primitives_and_bcl_value_operations()
    {
        var code = MarkerPreamble + """
public sealed class CleanClosedWorld
{
    [TalkDslUpdate]
    public string Update(int count)
    {
        var doubled = TestPrimitives.FormatCount(count);
        var remote = TestPrimitives.FetchRemote("https://example.com");
        return $"{Math.Abs(doubled)}:{remote.Trim()}";
    }
}
""";
        var result = await TalkDslAnalyzerRunner.AnalyzeCSharpAsync(code);
        Assert.Empty(result.CompilerErrors);
        Assert.DoesNotContain(result.AnalyzerDiagnostics, d => d.Id == TalkDslDiagnostics.ClosedWorldId);
    }

    [Fact]
    public async Task TDSL002_flags_direct_impure_primitive_in_render_and_allows_pure_and_update()
    {
        var code = MarkerPreamble + """
public sealed class DirectPurityApp
{
    [TalkDslRender]
    public string Render(int count)
    {
        var ok = TestPrimitives.FormatCount(count);
        var bad = TestPrimitives.FetchRemote("https://example.com");
        return $"{ok}:{bad}";
    }

    [TalkDslUpdate]
    public string Update(int count)
    {
        return TestPrimitives.FetchRemote($"https://example.com/{count}");
    }
}
""";
        var result = await TalkDslAnalyzerRunner.AnalyzeCSharpAsync(code);
        Assert.Empty(result.CompilerErrors);

        var tdsl002 = result.AnalyzerDiagnostics
            .Where(d => d.Id == TalkDslDiagnostics.RenderPurityId)
            .ToList();

        Assert.Single(tdsl002);
        Assert.Contains("TestPrimitives.FetchRemote", tdsl002[0].GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TDSL002_flags_transitive_impure_helper_on_both_helper_and_render_call_site()
    {
        var code = MarkerPreamble + """
public sealed class TransitivePurityApp
{
    [TalkDslPure]
    private string LeafHelper()
    {
        return TestPrimitives.FetchRemote("https://example.com/leaf");
    }

    [TalkDslPure]
    private string MiddleHelper() => LeafHelper();

    [TalkDslRender]
    public string Render()
    {
        return MiddleHelper();
    }
}
""";
        var result = await TalkDslAnalyzerRunner.AnalyzeCSharpAsync(code);
        Assert.Empty(result.CompilerErrors);

        var tdsl002 = result.AnalyzerDiagnostics
            .Where(d => d.Id == TalkDslDiagnostics.RenderPurityId)
            .ToList();

        Assert.Equal(2, tdsl002.Count);
        Assert.Contains(tdsl002, d => d.GetMessage().Contains("LeafHelper", StringComparison.Ordinal) &&
                                      d.GetMessage().Contains("reachable from render method", StringComparison.Ordinal));
        Assert.Contains(tdsl002, d => d.GetMessage().Contains("TransitivePurityApp.Render", StringComparison.Ordinal) &&
                                      d.GetMessage().Contains("transitively via", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TDSL003_flags_external_mutations_and_allows_non_escaping_local_and_builder_mutations()
    {
        var code = MarkerPreamble + """
public sealed class MutationApp
{
    private int _fieldCount;

    [TalkDslRender]
    public string RenderBad(ExternalModel model)
    {
        _fieldCount = 1;
        _fieldCount += 2;
        _fieldCount++;
        --_fieldCount;
        GlobalState.SharedCount = 9;
        model.Count = 5;

        int captured = 0;
        Func<int> escaping = () => captured++;
        return escaping().ToString();
    }

    [TalkDslRender]
    public string RenderGood(int seed)
    {
        int localSum = seed;
        localSum = localSum + 1;
        localSum += 2;
        localSum++;
        --localSum;

        var builder = new LocalWidgetBuilder();
        builder.Title = "Hello";
        builder.Items[0] = "World";

        var sb = new StringBuilder();
        sb.Append(builder.Title);
        sb.Append(localSum);
        return sb.ToString();
    }
}
""";
        var result = await TalkDslAnalyzerRunner.AnalyzeCSharpAsync(code);
        Assert.Empty(result.CompilerErrors);

        var tdsl003 = result.AnalyzerDiagnostics
            .Where(d => d.Id == TalkDslDiagnostics.NoExternalMutationId)
            .ToList();

        // Exactly the 7 external/captured mutations in RenderBad; 0 in RenderGood.
        Assert.Equal(7, tdsl003.Count);
        Assert.All(tdsl003, d =>
        {
            var line = d.Location.GetLineSpan().StartLinePosition.Line;
            var goodStart = code.Split('\n').Select((t, i) => (t, i)).First(x => x.t.Contains("RenderGood")).i;
            Assert.True(line < goodStart, $"Unexpected TDSL003 inside RenderGood at line {line}: {d.GetMessage()}");
        });
    }

    [Fact]
    public async Task TDSL004_flags_ambient_nondeterminism_and_task_run_in_render()
    {
        var code = MarkerPreamble + """
public sealed class NondeterministicApp
{
    [TalkDslRender]
    public string RenderBad()
    {
        var now = DateTime.Now;
        var guid = Guid.NewGuid();
        var r1 = new Random().Next();
        var r2 = Random.Shared.Next();
        var env = Environment.GetEnvironmentVariable("HOME");
        var task = Task.Run(() => 42);
        return $"{now}{guid}{r1}{r2}{env}{task.Id}";
    }

    [TalkDslRender]
    public string RenderGood(int value)
    {
        return $"Deterministic:{TestPrimitives.FormatCount(value)}";
    }
}
""";
        var result = await TalkDslAnalyzerRunner.AnalyzeCSharpAsync(code);
        Assert.Empty(result.CompilerErrors);

        var tdsl004 = result.AnalyzerDiagnostics
            .Where(d => d.Id == TalkDslDiagnostics.RenderDeterminismId)
            .ToList();

        Assert.Contains(tdsl004, d => d.GetMessage().Contains("DateTime.Now", StringComparison.Ordinal));
        Assert.Contains(tdsl004, d => d.GetMessage().Contains("Guid.NewGuid", StringComparison.Ordinal));
        Assert.Contains(tdsl004, d => d.GetMessage().Contains("Random", StringComparison.Ordinal));
        Assert.Contains(tdsl004, d => d.GetMessage().Contains("Environment.GetEnvironmentVariable", StringComparison.Ordinal));
        Assert.Contains(tdsl004, d => d.GetMessage().Contains("Task.Run", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Line_directives_map_TDSL001_through_TDSL004_back_to_talk_source_file_line_and_column()
    {
        var code = MarkerPreamble + """
public sealed class SourceMappedApp
{
    private int _state;

    [TalkDslRender]
    public object? Render()
    {
#line 42 "Counter.talk"
        var bad1 = Activator.CreateInstance(typeof(string));
#line 55 "Counter.talk"
        var bad2 = TestPrimitives.FetchRemote("https://example.com");
#line 68 "Counter.talk"
        _state = 1;
#line 81 "Counter.talk"
        var bad4 = DateTime.Now;
#line default
        return $"{bad1}{bad2}{bad4}";
    }
}
""";
        var result = await TalkDslAnalyzerRunner.AnalyzeCSharpAsync(code);
        Assert.Empty(result.CompilerErrors);

        var d1 = Assert.Single(result.AnalyzerDiagnostics, d => d.Id == TalkDslDiagnostics.ClosedWorldId);
        var d2 = Assert.Single(result.AnalyzerDiagnostics, d => d.Id == TalkDslDiagnostics.RenderPurityId);
        var d3 = Assert.Single(result.AnalyzerDiagnostics, d => d.Id == TalkDslDiagnostics.NoExternalMutationId);
        var d4 = Assert.Single(result.AnalyzerDiagnostics, d => d.Id == TalkDslDiagnostics.RenderDeterminismId);

        AssertMappedSpan(d1, "Counter.talk", expected1BasedLine: 42);
        AssertMappedSpan(d2, "Counter.talk", expected1BasedLine: 55);
        AssertMappedSpan(d3, "Counter.talk", expected1BasedLine: 68);
        AssertMappedSpan(d4, "Counter.talk", expected1BasedLine: 81);
    }

    [Fact]
    public async Task Emitted_csharp_carries_marker_attributes_line_directives_and_passes_all_analyzers()
    {
        var src = """
SmalltalkMVUApp subclass: #GuardedCounterApp
    instanceVariableNames: ''
    classVariableNames: ''.

GuardedCounterApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #count -> 0 }
]

GuardedCounterApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    | c |
    c := (model at: #count) ifNil: [ 0 ].
    ^ model at: #count putImmutable: (c + 1)
]

GuardedCounterApp >> formatCount: n [
    <protocol: 'pure'>
    ^ 'Count: ' , (n asString)
]

GuardedCounterApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    | c text |
    c := (model at: #count) ifNil: [ 0 ].
    text := self formatCount: c.
    ^ VerticalStack new
        add: (Label new text: text; yourself);
        yourself
]
""";
        var parser = new SmalltalkParser();
        var (classes, methods) = parser.ParseSource(src, "GuardedCounter.talk", TargetPlatform.Shared, "App");
        var csharp = new CSharpEmitter(new SelectorMapper(new InteropConfig()), NativeEmissionMode.Existing)
            .Emit(classes, methods);

        Assert.Contains("[TalkDslRender]", csharp, StringComparison.Ordinal);
        Assert.Contains("[TalkDslUpdate]", csharp, StringComparison.Ordinal);
        Assert.Contains("[TalkDslPure]", csharp, StringComparison.Ordinal);
        Assert.Contains("[TalkDslPrimitive(IsPure = true)]", csharp, StringComparison.Ordinal);
        Assert.Contains("[TalkDslPrimitive(IsPure = false)]", csharp, StringComparison.Ordinal);
        Assert.Contains("\"GuardedCounter.talk\"", csharp, StringComparison.Ordinal);

        var result = await TalkDslAnalyzerRunner.AnalyzeCSharpAsync(csharp);
        Assert.Empty(result.CompilerErrors);
        Assert.Empty(result.AnalyzerDiagnostics);
    }

    [Fact]
    public async Task RoslynTestingHarness_verifies_TDSL001_TDSL002_TDSL003_TDSL004_exact_spans()
    {
        var source = MarkerPreamble + """
public sealed class HarnessApp
{
    private int _count;

    [TalkDslRender]
    public string RenderViolations(ExternalModel model)
    {
        _ = {|#0:Activator.CreateInstance(typeof(object))|};
        _ = {|#1:TestPrimitives.FetchRemote("https://example.test")|};
        {|#2:HelperCallingImpure()|};
        {|#3:_count = 42|};
        {|#4:model.Count = 7|};
        _ = {|#5:DateTime.Now|};
        _ = {|#6:Guid.NewGuid()|};

        // Allowed: pure primitive + non-escaping local builder mutation.
        var builder = new LocalWidgetBuilder();
        builder.Title = TestPrimitives.FormatCount(21).ToString();
        builder.Items[0] = "item";
        return builder.Title;
    }

    [TalkDslPure]
    private void HelperCallingImpure()
    {
        _ = {|#7:TestPrimitives.FetchRemote("https://leaf.test")|};
    }

    [TalkDslUpdate]
    public string UpdateAllowed(int count)
    {
        return TestPrimitives.FetchRemote($"https://api.test/{TestPrimitives.FormatCount(count)}");
    }
}
""";

        var test = new CSharpAnalyzerTest<TalkDslGuardrailAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
            TestCode = source
        };

        test.ExpectedDiagnostics.Add(
            new DiagnosticResult(TalkDslDiagnostics.ClosedWorld)
                .WithLocation(0)
                .WithArguments("System.Activator.CreateInstance"));
        test.ExpectedDiagnostics.Add(
            new DiagnosticResult(TalkDslDiagnostics.RenderPurity)
                .WithLocation(1)
                .WithArguments("TestPrimitives.FetchRemote", "HarnessApp.RenderViolations", ""));
        test.ExpectedDiagnostics.Add(
            new DiagnosticResult(TalkDslDiagnostics.RenderPurity)
                .WithLocation(2)
                .WithArguments("TestPrimitives.FetchRemote", "HarnessApp.RenderViolations", " (transitively via HarnessApp.HelperCallingImpure)"));
        test.ExpectedDiagnostics.Add(
            new DiagnosticResult(TalkDslDiagnostics.NoExternalMutation)
                .WithLocation(3)
                .WithArguments("field '_count'"));
        test.ExpectedDiagnostics.Add(
            new DiagnosticResult(TalkDslDiagnostics.NoExternalMutation)
                .WithLocation(4)
                .WithArguments("model.Count"));
        test.ExpectedDiagnostics.Add(
            new DiagnosticResult(TalkDslDiagnostics.RenderDeterminism)
                .WithLocation(5)
                .WithArguments("System.DateTime.Now"));
        test.ExpectedDiagnostics.Add(
            new DiagnosticResult(TalkDslDiagnostics.RenderDeterminism)
                .WithLocation(6)
                .WithArguments("System.Guid.NewGuid()"));
        test.ExpectedDiagnostics.Add(
            new DiagnosticResult(TalkDslDiagnostics.RenderPurity)
                .WithLocation(7)
                .WithArguments("TestPrimitives.FetchRemote", "HarnessApp.HelperCallingImpure", " (reachable from render method 'HarnessApp.RenderViolations')"));

        await test.RunAsync();
    }

    [Fact]
    public async Task RoslynTestingHarness_accepts_pure_render_with_local_builders_and_impure_update()
    {
        var source = MarkerPreamble + """
public sealed class CleanHarnessApp
{
    [TalkDslRender]
    public string RenderClean(int count)
    {
        int localAcc = 0;
        localAcc += TestPrimitives.FormatCount(count);
        var builder = new LocalWidgetBuilder();
        builder.Title = localAcc.ToString();
        builder.Items[0] = "ok";
        return FormatSuffix(builder.Title);
    }

    [TalkDslPure]
    private static string FormatSuffix(string value)
        => value + "!";

    [TalkDslUpdate]
    public string UpdateWithImpurePrimitive(int count)
        => TestPrimitives.FetchRemote($"https://api.test/{count}");
}
""";

        var test = new CSharpAnalyzerTest<TalkDslGuardrailAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
            TestCode = source
        };

        await test.RunAsync();
    }

    private static void AssertMappedSpan(Diagnostic diag, string expectedFile, int expected1BasedLine)
    {
        var span = diag.Location.GetMappedLineSpan();
        Assert.True(span.HasMappedPath);
        Assert.Equal(expectedFile, span.Path);
        Assert.Equal(expected1BasedLine - 1, span.StartLinePosition.Line);
        Assert.True(span.StartLinePosition.Character > 0);
    }
}
