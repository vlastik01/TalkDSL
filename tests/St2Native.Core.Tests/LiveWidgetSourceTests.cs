using Xunit;
using St2Native.Core.Designer;
using St2Native.Core.Interpreter;
using St2Native.Core.Workspace;

namespace St2Native.Core.Tests;

public class LiveWidgetSourceTests
{
    private const string AppSource = """
        SmalltalkMVUApp subclass: #CounterCardsApp
            instanceVariableNames: ''
            classVariableNames: ''.

        CounterCardsApp >> init [
            <protocol: 'mvu-lifecycle'>
            ^ #{ #a -> 0. #b -> 0 }
        ]

        CounterCardsApp >> update: msg model: model [
            <protocol: 'mvu-lifecycle'>
            ^ model
        ]

        CounterCardsApp >> view: model dispatch: dispatch [
            <protocol: 'ui-views'>
            ^ VerticalStack new
                padding: 24;
                spacing: 16;
                add: ((self card: (model at: #a) dispatch: dispatch face: '#E1C3C3' radius: 12) margin: '0,4,0,0'; yourself);
                add: (self card: (model at: #b) dispatch: dispatch face: '#3ECC64' radius: 60);
                yourself
        ]

        CounterCardsApp >> card: count dispatch: dispatch face: cardColor radius: radius [
            <protocol: 'ui-views'>
            ^ Card new
                padding: 16;
                cornerRadius: radius;
                backgroundColor: cardColor;
                borderColor: '#E0E0E0';
                add: (HorizontalStack new
                    spacing: 16;
                    backgroundColor: #white;
                    add: (Label new
                        text: count asString;
                        width: 60;
                        fontSize: 22;
                        bold;
                        yourself);
                    add: (self button: '+' dispatch: dispatch);
                    yourself);
                yourself
        ]

        CounterCardsApp >> button: caption dispatch: dispatch [
            <protocol: 'ui-views'>
            ^ RaisedButton new
                text: caption;
                width: 60;
                pressAnimationMs: 90;
                "animateOnTap: #{ #kind -> #rotateTo. #ms -> 400 };"
                onTap: [ dispatch value: #inc ];
                yourself
        ]
        """;

    private const string Card = "card:dispatch:face:radius:";
    private const string Button = "button:dispatch:";

    [Fact]
    public void Reads_the_card_cascade_and_marks_parameters_as_expressions()
    {
        using var dir = new TempWorkspace(AppSource);
        Assert.True(LiveWidgetSource.TryRead(dir.Workspace, "CounterCardsApp", Card, 0, out var sheet, out var error), error);

        Assert.Equal("Card", sheet.Kind);
        var byKey = sheet.Properties.ToDictionary(p => p.Key);
        Assert.Equal("16", byKey["padding"].Value);
        Assert.True(byKey["padding"].IsLiteral);
        Assert.Equal("radius", byKey["cornerRadius"].Value);
        Assert.False(byKey["cornerRadius"].IsLiteral);
        Assert.Equal("'#E0E0E0'", byKey["borderColor"].Value);
        Assert.DoesNotContain("add", byKey.Keys);
        Assert.DoesNotContain(sheet.Options, o => o.Key == "padding");
    }

    [Fact]
    public void Interpreter_origins_open_the_same_widget()
    {
        using var dir = new TempWorkspace(AppSource);
        var app = dir.Workspace.Interpreter.Instantiate("CounterCardsApp");
        var model = dir.Workspace.Interpreter.SendMessage(app, "init");
        var view = (StWidgetNode)dir.Workspace.Interpreter.SendMessage(app, "view:dispatch:", model, "dispatch")!;
        var label = Find(view, n => n.Kind == "Label");
        Assert.NotNull(label);

        Assert.True(LiveWidgetSource.TryRead(dir.Workspace, label!.OriginClass!, label.OriginSelector!, label.OriginIndex,
            out var sheet, out var error), error);
        Assert.Equal("Label", sheet.Kind);
        Assert.Contains(sheet.Properties, p => p is { Key: "bold", IsFlag: true });
        Assert.Contains(sheet.Properties, p => p is { Key: "fontSize", Value: "22" });
    }

    [Fact]
    public void Changing_a_value_rewrites_only_that_message()
    {
        using var dir = new TempWorkspace(AppSource);
        var before = File.ReadAllText(dir.File);

        Assert.True(LiveWidgetSource.TrySet(dir.Workspace, "CounterCardsApp", Card, 0, "padding", "20", out var error), error);

        var after = File.ReadAllText(dir.File);
        Assert.Equal(before.Replace("padding: 16;\n        cornerRadius", "padding: 20;\n        cornerRadius"), after);
    }

    [Fact]
    public void Adding_a_property_uses_the_cascade_indent()
    {
        using var dir = new TempWorkspace(AppSource);

        Assert.True(LiveWidgetSource.TrySet(dir.Workspace, "CounterCardsApp", Card, 2, "margin", "4", out var error), error);

        var text = File.ReadAllText(dir.File);
        Assert.Contains("add: (Label new\n                margin: 4;\n                text: count asString;", text);
    }

    [Fact]
    public void Clearing_a_value_removes_its_line()
    {
        using var dir = new TempWorkspace(AppSource);
        var before = File.ReadAllText(dir.File);

        Assert.True(LiveWidgetSource.TrySet(dir.Workspace, "CounterCardsApp", Card, 2, "width", "", out var error), error);

        var after = File.ReadAllText(dir.File);
        Assert.Equal(before.Replace("\n                width: 60;", ""), after);
    }

    [Fact]
    public void Flags_toggle_as_unary_messages()
    {
        using var dir = new TempWorkspace(AppSource);
        var before = File.ReadAllText(dir.File);

        Assert.True(LiveWidgetSource.TrySetFlag(dir.Workspace, "CounterCardsApp", Card, 2, "bold", false, out var error), error);
        Assert.DoesNotContain("bold;", File.ReadAllText(dir.File));

        Assert.True(LiveWidgetSource.TrySetFlag(dir.Workspace, "CounterCardsApp", Card, 2, "bold", true, out error), error);
        Assert.Contains("add: (Label new\n                bold;\n                text: count asString;", File.ReadAllText(dir.File));
        Assert.NotEqual(before, File.ReadAllText(dir.File));
    }

    [Theory]
    [InlineData("'#E1C3C3'", "#E1C3C3")]
    [InlineData("#3ECC64", "#3ECC64")]
    [InlineData("#white", "white")]
    [InlineData("'red'", "red")]
    [InlineData("cardColor", "cardColor")]
    [InlineData("(model at: #tint)", null)]
    public void Color_swatch_reads_literal_colors(string value, string? expected)
    {
        Assert.Equal(expected, LiveWidgetSource.LiteralColorText(value));
    }

    [Fact]
    public void Color_keys_are_recognised()
    {
        Assert.True(LiveWidgetSource.IsColorKey("backgroundColor"));
        Assert.True(LiveWidgetSource.IsColorKey("color"));
        Assert.False(LiveWidgetSource.IsColorKey("cornerRadius"));
    }

    [Fact]
    public void Hex_colors_and_plain_text_are_quoted()
    {
        using var dir = new TempWorkspace(AppSource);

        Assert.True(LiveWidgetSource.TrySet(dir.Workspace, "CounterCardsApp", Card, 1, "backgroundColor", "#FF0000", out var error), error);
        Assert.True(LiveWidgetSource.TrySet(dir.Workspace, "CounterCardsApp", Button, 0, "text", "Go now", out error), error);

        var text = File.ReadAllText(dir.File);
        Assert.Contains("backgroundColor: '#FF0000';", text);
        Assert.Contains("text: 'Go now';", text);
    }

    [Fact]
    public void Comments_inside_the_cascade_survive_an_edit()
    {
        using var dir = new TempWorkspace(AppSource);

        Assert.True(LiveWidgetSource.TrySet(dir.Workspace, "CounterCardsApp", Button, 0, "pressAnimationMs", "120", out var error), error);

        var text = File.ReadAllText(dir.File);
        Assert.Contains("pressAnimationMs: 120;\n        \"animateOnTap: #{ #kind -> #rotateTo. #ms -> 400 };\"\n        onTap: [ dispatch value: #inc ];", text);
    }

    [Fact]
    public void Root_of_a_view_with_helper_cascades_is_editable()
    {
        using var dir = new TempWorkspace(AppSource);

        Assert.True(LiveWidgetSource.TrySet(dir.Workspace, "CounterCardsApp", "view:dispatch:", 0, "spacing", "8", out var error), error);

        var text = File.ReadAllText(dir.File);
        Assert.Contains("padding: 24;\n        spacing: 8;", text);
        Assert.Contains("margin: '0,4,0,0'; yourself);", text);
    }

    [Fact]
    public void Options_come_from_the_widget_class_and_its_superclasses()
    {
        var options = LiveWidgetSource.OptionsFor("Label").Select(o => o.Key).ToList();
        Assert.Contains("fontSize", options);
        Assert.Contains("backgroundColor", options);
        Assert.Contains("margin", options);
        Assert.DoesNotContain("add", options);
        Assert.DoesNotContain("onTap", options);
    }

    private static LiveWidgetCallSite CardCopy(int position)
        => new("CounterCardsApp", "view:dispatch:", 0, position, 2);

    [Fact]
    public void One_copy_reads_helper_values_with_its_call_site_overrides()
    {
        using var dir = new TempWorkspace(AppSource);
        Assert.True(LiveWidgetSource.TryReadCopy(dir.Workspace, "CounterCardsApp", Card, 0, CardCopy(0), out var sheet, out var error), error);

        var byKey = sheet.Properties.ToDictionary(p => p.Key);
        Assert.False(byKey["padding"].IsOverride);
        Assert.True(byKey["margin"].IsOverride);
        Assert.Equal("'0,4,0,0'", byKey["margin"].Value);
        Assert.DoesNotContain(sheet.Options, o => o.Key == "margin");
    }

    [Fact]
    public void Editing_one_copy_adds_to_its_existing_call_site_cascade()
    {
        using var dir = new TempWorkspace(AppSource);
        Assert.True(LiveWidgetSource.TrySetCopy(dir.Workspace, CardCopy(0), "backgroundColor", "#112233", out var error), error);

        var text = File.ReadAllText(dir.File);
        Assert.Contains("add: ((self card: (model at: #a) dispatch: dispatch face: '#E1C3C3' radius: 12) backgroundColor: '#112233'; margin: '0,4,0,0'; yourself);", text);
        Assert.Contains("backgroundColor: cardColor;", text);
        Assert.Contains("add: (self card: (model at: #b) dispatch: dispatch face: '#3ECC64' radius: 60);", text);
    }

    [Fact]
    public void Editing_a_bare_call_wraps_it_and_clearing_unwraps_it()
    {
        using var dir = new TempWorkspace(AppSource);
        var before = File.ReadAllText(dir.File);
        Assert.True(LiveWidgetSource.TrySetCopy(dir.Workspace, CardCopy(1), "cornerRadius", "8", out var error), error);
        Assert.Contains("add: ((self card: (model at: #b) dispatch: dispatch face: '#3ECC64' radius: 60) cornerRadius: 8; yourself);",
            File.ReadAllText(dir.File));

        Assert.True(LiveWidgetSource.TrySetCopy(dir.Workspace, CardCopy(1), "cornerRadius", "", out error), error);
        Assert.Equal(before, File.ReadAllText(dir.File));
    }

    [Fact]
    public void A_copy_override_reaches_only_that_card_at_runtime()
    {
        using var dir = new TempWorkspace(AppSource);
        Assert.True(LiveWidgetSource.TrySetCopy(dir.Workspace, CardCopy(1), "cornerRadius", "8", out var error), error);
        var app = dir.Workspace.Interpreter.Instantiate("CounterCardsApp");
        var model = dir.Workspace.Interpreter.SendMessage(app, "init");
        var view = (StWidgetNode)dir.Workspace.Interpreter.SendMessage(app, "view:dispatch:", model, "dispatch")!;
        Assert.Equal(12, Convert.ToInt32(view.Children[0].Props["cornerRadius"]));
        Assert.Equal(8, Convert.ToInt32(view.Children[1].Props["cornerRadius"]));
    }

    [Fact]
    public void A_parent_that_adds_children_differently_refuses_copy_edits()
    {
        using var dir = new TempWorkspace(AppSource);
        Assert.False(LiveWidgetSource.TrySetCopy(dir.Workspace, new LiveWidgetCallSite("CounterCardsApp", "view:dispatch:", 0, 0, 3),
            "cornerRadius", "8", out var error));
        Assert.Contains("loop", error);
    }

    [Fact]
    public void Specializing_the_button_in_the_second_card_threads_an_argument()
    {
        using var dir = new TempWorkspace(AppSource);
        // Card widget #1 is the HorizontalStack; its add: child 1 is the button.
        var chain = new[]
        {
            new LiveWidgetInvocation("CounterCardsApp", Card, CardCopy(1)),
            new LiveWidgetInvocation("CounterCardsApp", Button, new LiveWidgetCallSite("CounterCardsApp", Card, 1, 1, 2))
        };
        Assert.True(LiveWidgetSource.TrySpecializeProperty(
            dir.Workspace, chain, leafOriginIndex: 0, "backgroundColor", "#FF0000", out var newSelector, out var error), error);
        Assert.Equal("button:dispatch:backgroundColor:", newSelector);

        var text = File.ReadAllText(dir.File);
        Assert.Contains("CounterCardsApp >> button: caption dispatch: dispatch backgroundColor: backgroundColor [", text);
        Assert.Contains("backgroundColor: backgroundColor;", text);
        Assert.Contains("CounterCardsApp >> card: count dispatch: dispatch face: cardColor radius: radius backgroundColor: backgroundColor [", text);
        Assert.Contains("face: '#3ECC64' radius: 60 backgroundColor: '#FF0000'", text);
        Assert.Contains("face: '#E1C3C3' radius: 12 backgroundColor: nil", text);

        var app = dir.Workspace.Interpreter.Instantiate("CounterCardsApp");
        var model = dir.Workspace.Interpreter.SendMessage(app, "init");
        var view = (StWidgetNode)dir.Workspace.Interpreter.SendMessage(app, "view:dispatch:", model, "dispatch")!;
        var first = Find(view.Children[0], n => n.Kind == "RaisedButton")!;
        var second = Find(view.Children[1], n => n.Kind == "RaisedButton")!;
        Assert.Equal("#FF0000", second.Props["backgroundColor"]?.ToString());
        Assert.NotEqual("#FF0000", first.Props.GetValueOrDefault("backgroundColor")?.ToString());
    }

    private const string TwoButtonsApp = """
        SmalltalkMVUApp subclass: #TwoButtonsApp
            instanceVariableNames: ''
            classVariableNames: ''.

        TwoButtonsApp >> init [
            <protocol: 'mvu-lifecycle'>
            ^ #{ }
        ]

        TwoButtonsApp >> update: msg model: model [
            <protocol: 'mvu-lifecycle'>
            ^ model
        ]

        TwoButtonsApp >> view: model dispatch: dispatch [
            <protocol: 'ui-views'>
            ^ self card: dispatch
        ]

        TwoButtonsApp >> card: dispatch [
            <protocol: 'ui-views'>
            ^ Card new
                add: (self button: '+' face: '#FBC02D' dispatch: dispatch);
                add: (self button: '-' face: '#E53935' dispatch: dispatch);
                yourself
        ]

        TwoButtonsApp >> button: caption face: face dispatch: dispatch [
            <protocol: 'ui-views'>
            ^ RaisedButton new
                text: caption;
                backgroundColor: face;
                yourself
        ]
        """;

    [Fact]
    public void Specializing_one_of_two_buttons_does_not_change_the_other()
    {
        using var dir = new TempWorkspace(TwoButtonsApp);
        // view draws card once; card add:0 is +, add:1 is -. Specialize the minus button.
        var chain = new[]
        {
            new LiveWidgetInvocation("TwoButtonsApp", "button:face:dispatch:",
                new LiveWidgetCallSite("TwoButtonsApp", "card:", 0, 1, 2))
        };
        Assert.True(LiveWidgetSource.TrySpecializeProperty(
            dir.Workspace, chain, leafOriginIndex: 0, "backgroundColor", "#00FF00", out var sel, out var error), error);
        Assert.Equal("button:face:dispatch:backgroundColor:", sel);

        var text = File.ReadAllText(dir.File);
        // The other button keeps its old color (copied from its face: argument); only "-" changes.
        Assert.Contains("add: (self button: '+' face: '#FBC02D' dispatch: dispatch backgroundColor: '#FBC02D');", text);
        Assert.Contains("add: (self button: '-' face: '#E53935' dispatch: dispatch backgroundColor: '#00FF00');", text);

        var app = dir.Workspace.Interpreter.Instantiate("TwoButtonsApp");
        var model = dir.Workspace.Interpreter.SendMessage(app, "init");
        var view = (StWidgetNode)dir.Workspace.Interpreter.SendMessage(app, "view:dispatch:", model, "dispatch")!;
        Assert.Equal("#FBC02D", view.Children[0].Props["backgroundColor"]?.ToString());
        Assert.Equal("#00FF00", view.Children[1].Props["backgroundColor"]?.ToString());
    }

    [Fact]
    public void Detaching_the_label_copies_only_the_card_method()
    {
        using var dir = new TempWorkspace(AppSource);
        Assert.True(LiveWidgetSource.TryDetach(dir.Workspace, [new LiveWidgetInvocation("CounterCardsApp", Card, CardCopy(0))],
            out var cardCopy, out var error), error);
        Assert.Equal("card2:dispatch:face:radius:", cardCopy);
        Assert.Contains("add: ((self card2: (model at: #a) dispatch: dispatch face: '#E1C3C3' radius: 12) margin: '0,4,0,0'; yourself);",
            File.ReadAllText(dir.File));
        Assert.True(LiveWidgetSource.TryRead(dir.Workspace, "CounterCardsApp", cardCopy, 2, out var sheet, out error), error);
        Assert.Equal("Label", sheet.Kind);
    }


    private const string MyAwesomeApp = """
SmalltalkMVUApp subclass: #MyawsomeappApp
    instanceVariableNames: ''
    classVariableNames: ''.

MyawsomeappApp >> init [
    <protocol: 'mvu-lifecycle'>
    ^ #{ #customCount -> 0. #nativeCount -> 0 }
]

MyawsomeappApp >> update: msg model: model [
    <protocol: 'mvu-lifecycle'>
    (msg == #customIncrement) ifTrue: [ ^ model at: #customCount putImmutable: ((model at: #customCount) + 1) ].
    (msg == #customDecrement) ifTrue: [ ^ model at: #customCount putImmutable: ((model at: #customCount) - 1) ].
    (msg == #nativeIncrement) ifTrue: [ ^ model at: #nativeCount putImmutable: ((model at: #nativeCount) + 1) ].
    (msg == #nativeDecrement) ifTrue: [ ^ model at: #nativeCount putImmutable: ((model at: #nativeCount) - 1) ].
    ^ model
]

MyawsomeappApp >> view: model dispatch: dispatch [
    <protocol: 'ui-views'>
    ^ VerticalStack new
        padding: 24;
        spacing: 16;
        add: ((self counterCard: (model at: #customCount) increment: #customIncrement decrement: #customDecrement
            dispatch: dispatch nativePress: false
            face: '#E1C3C3' radius: 12 rowRadius: 12 countSize: 40) margin: '0,4,0,0'; yourself);
        add: (self counterCard: (model at: #nativeCount) increment: #nativeIncrement decrement: #nativeDecrement
            dispatch: dispatch nativePress: true
            face: '#3ECC64' radius: 60 rowRadius: 15 countSize: 22);
        yourself
]

MyawsomeappApp >> counterCard: count increment: incMsg decrement: decMsg dispatch: dispatch nativePress: native face: cardColor radius: radius rowRadius: rowRadius countSize: countSize [
    <protocol: 'ui-views'>
    ^ Card new
        padding: 16;
        spacing: 12;
        cornerRadius: radius;
        backgroundColor: cardColor;
        borderColor: '#E0E0E0';
        borderThickness: 1;
        shadowColor: '#000000';
        shadowOpacity: 0.12;
        shadowRadius: 8;
        shadowOffset: '0,2';
        add: (HorizontalStack new
            spacing: 16;
            backgroundColor: #white;
            cornerRadius: rowRadius;
            add: (Label new
                text: count asString;
                width: 60;
                fontSize: countSize;
                bold;
                alignment: #end;
                verticalAlignment: #center;
                yourself);
            add: (self counterButton: '+' face: '#FBC02D' edge: '#C49000' ink: #black msg: incMsg dispatch: dispatch nativePress: native);
            yourself);
        add: ((self counterButton: '-' face: '#E53935' edge: '#8E0000' ink: #white msg: decMsg dispatch: dispatch nativePress: native)
            margin: '76,0,0,0';
            yourself);
        yourself
]

MyawsomeappApp >> counterButton: caption face: face edge: edge ink: ink msg: msg dispatch: dispatch nativePress: native [
    <protocol: 'ui-views'>
    ^ RaisedButton new
        text: caption;
        backgroundColor: face;
        borderColor: edge;
        foregroundColor: ink;
        width: 60;
        depth: 6;
        pressAnimationMs: 90;
        "animateOnTap: #{ #kind -> #rotateTo. #from -> 0. #to -> 360. #ms -> 400 };"
        nativePress: native;
        fontSize: 22;
        bold;
        onTap: [ dispatch value: msg ];
        yourself
]

""";

    [Fact]
    public void Specializing_myawesomeapp_button_changes_only_that_instance()
    {
        using var dir = new TempWorkspace(MyAwesomeApp);
        var app = dir.Workspace.Interpreter.Instantiate("MyawsomeappApp");
        var model = dir.Workspace.Interpreter.SendMessage(app, "init");
        var view = (StWidgetNode)dir.Workspace.Interpreter.SendMessage(app, "view:dispatch:", model, "dispatch")!;

        static (string, string, int) OriginOf(StWidgetNode n) => (n.OriginClass ?? "", n.OriginSelector ?? "", n.OriginIndex);
        var parents = new Dictionary<StWidgetNode, StWidgetNode>(ReferenceEqualityComparer.Instance);
        var counts = new Dictionary<(string, string, int), int>();
        void Walk(StWidgetNode n)
        {
            var key = OriginOf(n);
            counts[key] = counts.GetValueOrDefault(key) + 1;
            foreach (var c in n.Children) { parents[c] = n; Walk(c); }
        }
        Walk(view);

        var plus = Find(view.Children[1], n => n.Kind == "RaisedButton" && Equals(n.Props.GetValueOrDefault("text")?.ToString(), "+"))!;
        var chain = new List<LiveWidgetInvocation>();
        var current = plus;
        while (true)
        {
            var (cls, sel, _) = OriginOf(current);
            var root = current;
            while (parents.TryGetValue(root, out var up) && OriginOf(up).Item1 == cls && OriginOf(up).Item2 == sel)
                root = up;
            Assert.True(parents.TryGetValue(root, out var parent));
            var (pCls, pSel, pIdx) = OriginOf(parent!);
            var position = parent!.Children.FindIndex(c => ReferenceEquals(c, root));
            chain.Add(new LiveWidgetInvocation(cls, sel, new LiveWidgetCallSite(pCls, pSel, pIdx, position, parent.Children.Count)));
            if (counts.GetValueOrDefault(OriginOf(parent)) <= 1) break;
            current = parent;
        }
        chain.Reverse();

        Assert.True(LiveWidgetSource.TrySpecializeProperty(
            dir.Workspace, chain, plus.OriginIndex, "backgroundColor", "#112233", out _, out var error), error);

        app = dir.Workspace.Interpreter.Instantiate("MyawsomeappApp");
        model = dir.Workspace.Interpreter.SendMessage(app, "init");
        view = (StWidgetNode)dir.Workspace.Interpreter.SendMessage(app, "view:dispatch:", model, "dispatch")!;
        var a = Find(view.Children[0], n => n.Kind == "RaisedButton" && Equals(n.Props.GetValueOrDefault("text")?.ToString(), "+"))!;
        var b = Find(view.Children[1], n => n.Kind == "RaisedButton" && Equals(n.Props.GetValueOrDefault("text")?.ToString(), "+"))!;
        Assert.NotEqual("#112233", a.Props.GetValueOrDefault("backgroundColor")?.ToString());
        Assert.Equal("#112233", b.Props.GetValueOrDefault("backgroundColor")?.ToString());
    }

    [Fact]
    public void Live_edit_after_an_external_save_does_not_splice_methods()
    {
        using var dir = new TempWorkspace(MyAwesomeApp);
        // Parse once, then change the file behind the workspace (as another editor would):
        // every method below view: shifts, so the old offsets point into the wrong text.
        var original = File.ReadAllText(dir.File);
        File.WriteAllText(dir.File, original.Replace(
            "countSize: 40)", "countSize: 40 )"));

        var chain = new[]
        {
            new LiveWidgetInvocation("MyawsomeappApp", "counterCard:increment:decrement:dispatch:nativePress:face:radius:rowRadius:countSize:",
                new LiveWidgetCallSite("MyawsomeappApp", "view:dispatch:", 0, 1, 2)),
            new LiveWidgetInvocation("MyawsomeappApp", "counterButton:face:edge:ink:msg:dispatch:nativePress:",
                new LiveWidgetCallSite("MyawsomeappApp", "counterCard:increment:decrement:dispatch:nativePress:face:radius:rowRadius:countSize:", 1, 1, 2))
        };
        Assert.True(LiveWidgetSource.TrySpecializeProperty(
            dir.Workspace, chain, 0, "backgroundColor", "#112233", out _, out var error), error);

        var reparsed = new SmalltalkWorkspace(dir.Workspace.ProjectRoot);
        var selectors = reparsed.AllMethods.Where(m => m.ClassName == "MyawsomeappApp").Select(m => m.Selector).ToList();
        Assert.Contains("view:dispatch:", selectors);
        Assert.Contains(selectors, s => s.StartsWith("counterCard:", StringComparison.Ordinal));
        Assert.Contains(selectors, s => s.StartsWith("counterButton:", StringComparison.Ordinal));
        Assert.DoesNotContain("MyawsomeappApp >> counterCard:", reparsed.AllMethods.Single(m => m.Selector == "view:dispatch:").RawSource[1..]);
    }

    [Fact]
    public void Myawsomeapp_mvu_loop_still_runs_after_a_live_specialize()
    {
        using var dir = new TempWorkspace(MyAwesomeApp);
        var chain = new[]
        {
            new LiveWidgetInvocation("MyawsomeappApp", "counterCard:increment:decrement:dispatch:nativePress:face:radius:rowRadius:countSize:",
                new LiveWidgetCallSite("MyawsomeappApp", "view:dispatch:", 0, 1, 2)),
            new LiveWidgetInvocation("MyawsomeappApp", "counterButton:face:edge:ink:msg:dispatch:nativePress:",
                new LiveWidgetCallSite("MyawsomeappApp", "counterCard:increment:decrement:dispatch:nativePress:face:radius:rowRadius:countSize:", 1, 1, 2))
        };
        Assert.True(LiveWidgetSource.TrySpecializeProperty(
            dir.Workspace, chain, 0, "backgroundColor", "#112233", out _, out var error), error);

        var interp = dir.Workspace.Interpreter;
        var app = interp.Evaluate("MyawsomeappApp new");
        var (model, _) = StTransition.Unwrap(interp.SendMessage(app, "init"));
        foreach (var msg in new[] { "#customIncrement", "#customIncrement", "#nativeDecrement" })
            (model, _) = StTransition.Unwrap(interp.SendMessage(app, "update:model:", interp.Evaluate(msg), model));

        var dict = (Dictionary<object, object?>)model!;
        Assert.Equal(2, Convert.ToInt32(dict.First(kv => kv.Key.ToString()!.Contains("customCount")).Value));
        Assert.Equal(-1, Convert.ToInt32(dict.First(kv => kv.Key.ToString()!.Contains("nativeCount")).Value));
        Assert.NotNull(interp.SendMessage(app, "view:dispatch:", model, interp.Evaluate("[:m | m]")));
    }

    [Fact]
    public void Browser_save_of_a_method_held_across_another_save_lands_on_that_method()
    {
        using var dir = new TempWorkspace(MyAwesomeApp);
        var update = dir.Workspace.AllMethods.Single(m => m.Selector == "update:model:");
        var view = dir.Workspace.AllMethods.Single(m => m.Selector == "view:dispatch:");
        // An earlier method grows; update: below it moves, but the browser still holds the old node.
        var init = dir.Workspace.AllMethods.Single(m => m.Selector == "init");
        dir.Workspace.SaveMethodSource(init, init.RawSource.Replace("^ #{", "\"start\"\n    ^ #{"), rebuildTargets: false);

        dir.Workspace.SaveMethodSource(update, update.RawSource.Replace("^ model\n]", "^ model copy\n]"), rebuildTargets: false);

        var reparsed = new SmalltalkWorkspace(dir.Workspace.ProjectRoot);
        Assert.Contains("^ model copy", reparsed.AllMethods.Single(m => m.Selector == "update:model:").RawSource);
        Assert.Equal(view.RawSource, reparsed.AllMethods.Single(m => m.Selector == "view:dispatch:").RawSource);
        Assert.Equal(5, reparsed.AllMethods.Count(m => m.ClassName == "MyawsomeappApp"));
    }

    [Fact]
    public void Saving_over_a_method_changed_on_disk_is_refused()
    {
        using var dir = new TempWorkspace(MyAwesomeApp);
        var stale = dir.Workspace.AllMethods.Single(m => m.Selector.StartsWith("counterButton:", StringComparison.Ordinal));
        File.WriteAllText(dir.File, "\n\n" + File.ReadAllText(dir.File).Replace("pressAnimationMs: 90", "pressAnimationMs: 95"));
        var before = File.ReadAllText(dir.File);

        Assert.Throws<InvalidOperationException>(() =>
            dir.Workspace.SaveMethodSource(stale, stale.RawSource.Replace("width: 60", "width: 70"), rebuildTargets: false));
        Assert.Equal(before, File.ReadAllText(dir.File));
    }

    [Fact]
    public void RebuildAllTargets_for_Myawsomeapp_does_not_oom()
    {
        using var dir = new TempWorkspace(MyAwesomeApp);
        Directory.CreateDirectory(Path.Combine(dir.Workspace.ProjectRoot, "Projects"));
        System.IO.File.WriteAllText(Path.Combine(dir.Workspace.ProjectRoot, "Projects", "Projects.st"), """
            TalkDSLProject subclass: #MyawsomeappProject
                instanceVariableNames: ''
                classVariableNames: ''.
            MyawsomeappProject class >> spec [
                <protocol: 'project-spec'>
                ^ #{ #name -> 'Myawsomeapp'. #entryClass -> #MyawsomeappApp. #packages -> #( 'App' ). #targets -> #( #swift #kotlin #csharpDesktop ). #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ). #interopLibraries -> #( ). #assets -> #( ) }
            ]
            """);
        var ws = new SmalltalkWorkspace(dir.Workspace.ProjectRoot);
        ws.RebuildAllTargets();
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
            _dir = Path.Combine(Path.GetTempPath(), "talkdsl-sheet-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_dir, "Shared"));
            File = Path.Combine(_dir, "Shared", "Cards.st");
            System.IO.File.WriteAllText(File, source);
            Workspace = new SmalltalkWorkspace(_dir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, recursive: true); } catch { /* temp */ }
        }
    }
}
