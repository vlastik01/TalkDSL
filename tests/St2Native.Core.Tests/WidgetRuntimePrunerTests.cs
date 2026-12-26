using St2Native.Core.Ast;
using St2Native.Core.Emitters;
using St2Native.Core.Workspace;
using Xunit;

namespace St2Native.Core.Tests;

public class WidgetRuntimePrunerTests
{
    private static (List<ClassNode> Classes, List<MethodNode> Methods) App(string view)
    {
        var app = new ClassNode { Name = "DemoApp", SuperclassName = "SmalltalkMVUApp" };
        var methods = new List<MethodNode>
        {
            new() { ClassName = "DemoApp", Selector = "init", BodySource = "    ^ #{ #count -> 0 }" },
            new()
            {
                ClassName = "DemoApp",
                Selector = "update:model:",
                Parameters = ["msg", "model"],
                BodySource = "    ^ model"
            },
            new()
            {
                ClassName = "DemoApp",
                Selector = "view:dispatch:",
                Parameters = ["model", "dispatch"],
                Protocol = "ui-views",
                BodySource = view
            }
        };
        return ([app], methods);
    }

    private const string CounterView =
        "    ^ VerticalStack new\n" +
        "        add: (Label new text: 'Count'; yourself);\n" +
        "        add: (Button new text: '+'; onTap: [ dispatch value: #inc ]; yourself);\n" +
        "        yourself";

    private static SelectorMapper Mapper() => SelectorMapper.LoadFromDirectory(Path.GetTempPath());

    [Fact]
    public void Swift_runtime_keeps_only_the_widgets_the_app_builds()
    {
        var (classes, methods) = App(CounterView);

        var swift = new SwiftEmitter(Mapper()).Emit(classes, methods);

        Assert.DoesNotContain("SsRadialGaugeChart", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("case \"RadialGaugeChart\"", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("case \"DatePicker\"", swift, StringComparison.Ordinal);
        Assert.Contains("case \"Button\":", swift, StringComparison.Ordinal);
        Assert.Contains("case \"Label\":", swift, StringComparison.Ordinal);
        Assert.Contains("case \"VerticalStack\", \"Card\":", swift, StringComparison.Ordinal);
    }

    [Fact]
    public void Swift_runtime_keeps_a_widget_once_the_app_uses_it()
    {
        var (classes, methods) = App("    ^ RadialGaugeChart new value: 40; yourself");

        var swift = new SwiftEmitter(Mapper()).Emit(classes, methods);

        Assert.Contains("struct SsRadialGaugeChart", swift, StringComparison.Ordinal);
        Assert.Contains("case \"RadialGaugeChart\":", swift, StringComparison.Ordinal);
        Assert.DoesNotContain("case \"DoughnutChart\":", swift, StringComparison.Ordinal);
    }

    [Fact]
    public void Kotlin_desktop_renderer_drops_unused_arms()
    {
        var (classes, methods) = App(CounterView);
        var emitter = new KotlinEmitter(Mapper());
        var app = emitter.Emit(classes, methods);
        var full = emitter.EmitMainKt(classes, null);

        var pruned = WidgetRuntimePruner.PruneKotlin(full, WidgetRuntimePruner.KindsUsed([app]), [app]);

        Assert.True(pruned.Length < full.Length);
        Assert.Contains("\"Button\" ->", pruned, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Slider\" ->", pruned, StringComparison.Ordinal);
    }

    [Fact]
    public void Desktop_runtime_drops_unused_cases_but_keeps_goto_targets()
    {
        var (classes, methods) = App("    ^ ImageButton new source: 'a.png'; yourself");
        var emitter = new CSharpDesktopEmitter(Mapper());
        var app = emitter.Emit(classes, methods);
        var full = emitter.EmitDesktopRuntime(classes);

        var pruned = WidgetRuntimePruner.PruneCSharp(full, WidgetRuntimePruner.KindsUsed([app]), [app]);

        Assert.True(pruned.Length < full.Length);
        Assert.Contains("case \"ImageButton\":", pruned, StringComparison.Ordinal);
        Assert.Contains("case \"Image\":", pruned, StringComparison.Ordinal);
        Assert.DoesNotContain("case \"Slider\":", pruned, StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_is_pruned_when_a_widget_kind_is_computed()
    {
        Assert.Null(WidgetRuntimePruner.KindsUsed(["let w = TalkDSLWidget(kindName)"]));
        Assert.Null(WidgetRuntimePruner.KindsUsed(["val w = Widget(kindName)"]));
        Assert.NotNull(WidgetRuntimePruner.KindsUsed(["class TalkDSLWidget(val kind: String) {", "public TalkDSLWidget(string kind) => Kind = kind;"]));
        Assert.NotNull(WidgetRuntimePruner.KindsUsed(["class Widget(val kind: String) {"]));
        var scrubbed = WidgetRuntimePruner.KindsUsed(["val w = Widget(\"Label\")", "ssWidgetAdd(w, Widget(\"Button\"))"]);
        Assert.NotNull(scrubbed);
        Assert.Contains("Label", scrubbed);
        Assert.Contains("Button", scrubbed);

        const string runtime = "switch node.kind {\n        case \"Label\":\n            a()\n        default:\n            b()\n}";
        Assert.Equal(runtime, WidgetRuntimePruner.PruneSwift(runtime, null));
    }

    [Fact]
    public void Stacked_csharp_labels_keep_their_shared_body()
    {
        const string runtime =
            "        switch (node.Kind)\n" +
            "        {\n" +
            "            case \"A\":\n" +
            "            case \"B\":\n" +
            "                return 1;\n" +
            "            case \"C\":\n" +
            "                return 2;\n" +
            "            default:\n" +
            "                return 0;\n" +
            "        }";

        var pruned = WidgetRuntimePruner.PruneCSharp(runtime, new HashSet<string> { "A" });

        Assert.Contains("case \"A\":", pruned, StringComparison.Ordinal);
        Assert.Contains("case \"B\":", pruned, StringComparison.Ordinal);
        Assert.Contains("return 1;", pruned, StringComparison.Ordinal);
        Assert.DoesNotContain("case \"C\":", pruned, StringComparison.Ordinal);
        Assert.Contains("default:", pruned, StringComparison.Ordinal);
    }
}
