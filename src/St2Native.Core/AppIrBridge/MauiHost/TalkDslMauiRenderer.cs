using St2Native.Core.Interpreter;

namespace TalkDsl.MauiHost;

/// <summary>Builds MAUI controls from a TalkDSL widget tree.</summary>
public static class TalkDslMauiRenderer
{
    public static View Build(StWidgetNode node, string projectRoot, Action<object?> dispatch)
    {
        if (IsHidden(node))
            return new BoxView { IsVisible = false, HeightRequest = 0, WidthRequest = 0 };

        View view = node.Kind switch
        {
            "Label" => BuildLabel(node),
            "Button" => BuildButton(node, dispatch),
            "TextField" or "Editor" or "SearchBar" => BuildEntry(node, dispatch),
            "VerticalStack" or "ContentPage" or "NavigationPage" or "ScrollView" => BuildStack(node, projectRoot, dispatch, vertical: true),
            "HorizontalStack" => BuildStack(node, projectRoot, dispatch, vertical: false),
            "Grid" => BuildGrid(node, projectRoot, dispatch),
            "Overlay" or "Card" or "Border" => BuildOverlay(node, projectRoot, dispatch),
            "Flyout" => BuildFlyout(node, projectRoot, dispatch),
            "Image" or "ImageButton" => BuildImage(node, projectRoot, dispatch),
            "Switch" => BuildSwitch(node, dispatch),
            "Slider" => BuildSlider(node, dispatch),
            "CheckBox" => BuildCheckBox(node, dispatch),
            "ProgressBar" or "BarGaugeChart" => BuildProgress(node),
            "RadialGaugeChart" => BuildGaugeLabel(node),
            "ListView" => BuildList(node, dispatch),
            "Spacer" => new BoxView { HeightRequest = Number(node, "minLength", 12), Color = Colors.Transparent },
            "ActivityIndicator" => new ActivityIndicator { IsRunning = true },
            _ => BuildFallback(node, projectRoot, dispatch)
        };

        ApplyBox(view, node);
        WireTap(view, node, dispatch);
        return view;
    }

    private static Label BuildLabel(StWidgetNode node)
    {
        var label = new Label
        {
            Text = Text(node, "text"),
            FontSize = Number(node, "fontSize", 14),
            LineBreakMode = LineBreakMode.WordWrap
        };
        if (Brush(node, "color") is Color color) label.TextColor = color;
        if (Flag(node, "bold")) label.FontAttributes = FontAttributes.Bold;
        return label;
    }

    private static Button BuildButton(StWidgetNode node, Action<object?> dispatch)
    {
        var button = new Button { Text = Text(node, "text") };
        if (Brush(node, "backgroundColor") is Color bg) button.BackgroundColor = bg;
        if (Brush(node, "color") is Color fg) button.TextColor = fg;
        if (node.Props.TryGetValue("enabled", out var enabled) && enabled is false)
            button.IsEnabled = false;
        button.Clicked += (_, _) => Fire(node, "onTap", dispatch, node.OnTap);
        return button;
    }

    private static Entry BuildEntry(StWidgetNode node, Action<object?> dispatch)
    {
        var entry = new Entry
        {
            Text = Text(node, "text"),
            Placeholder = Text(node, "placeholder"),
            IsPassword = Flag(node, "isPassword")
        };
        entry.TextChanged += (_, e) => FireValue(node, "onChange", dispatch, e.NewTextValue);
        entry.Completed += (_, _) => Fire(node, "onSubmit", dispatch, null);
        return entry;
    }

    private static View BuildStack(StWidgetNode node, string projectRoot, Action<object?> dispatch, bool vertical)
    {
        Layout stack = vertical
            ? new VerticalStackLayout { Spacing = Number(node, "spacing", 8) }
            : new HorizontalStackLayout { Spacing = Number(node, "spacing", 8) };
        foreach (var child in VisibleChildren(node))
            stack.Add(Build(child, projectRoot, dispatch));
        if (node.Kind == "ScrollView")
            return new ScrollView { Content = stack };
        return stack;
    }

    private static Grid BuildGrid(StWidgetNode node, string projectRoot, Action<object?> dispatch)
    {
        var grid = new Grid
        {
            ColumnSpacing = Number(node, "spacing", 0),
            RowSpacing = Number(node, "spacing", 0)
        };
        foreach (var child in VisibleChildren(node))
        {
            var view = Build(child, projectRoot, dispatch);
            Grid.SetRow(view, (int)Number(child, "row", 0));
            Grid.SetColumn(view, (int)Number(child, "column", 0));
            Grid.SetRowSpan(view, Math.Max(1, (int)Number(child, "rowSpan", 1)));
            Grid.SetColumnSpan(view, Math.Max(1, (int)Number(child, "columnSpan", 1)));
            grid.Add(view);
        }
        return grid;
    }

    private static Grid BuildOverlay(StWidgetNode node, string projectRoot, Action<object?> dispatch)
    {
        var grid = new Grid();
        if (Brush(node, "backgroundColor") is Color bg) grid.BackgroundColor = bg;
        foreach (var child in VisibleChildren(node))
            grid.Add(Build(child, projectRoot, dispatch));
        return grid;
    }

    private static Grid BuildFlyout(StWidgetNode node, string projectRoot, Action<object?> dispatch)
    {
        var grid = new Grid();
        var detail = Child(node, "detail") ?? node.Children.ElementAtOrDefault(1) ?? node.Children.FirstOrDefault();
        var flyout = Child(node, "flyout") ?? node.Children.FirstOrDefault();
        if (detail is not null)
            grid.Add(Build(detail, projectRoot, dispatch));
        if (IsOpen(node) && flyout is not null)
        {
            var pane = Build(flyout, projectRoot, dispatch);
            pane.WidthRequest = Number(node, "paneWidth", 260);
            pane.HorizontalOptions = LayoutOptions.Start;
            pane.BackgroundColor = Colors.White;
            grid.Add(pane);
        }
        return grid;
    }

    private static Image BuildImage(StWidgetNode node, string projectRoot, Action<object?> dispatch)
    {
        var image = new Image { Aspect = Aspect.AspectFit };
        var source = Text(node, "source");
        var path = ResolveAsset(projectRoot, source);
        if (path is not null) image.Source = ImageSource.FromFile(path);
        if (Number(node, "width", 0) is var w && w > 0) image.WidthRequest = w;
        if (Number(node, "height", 0) is var h && h > 0) image.HeightRequest = h;
        WireTap(image, node, dispatch);
        return image;
    }

    private static Switch BuildSwitch(StWidgetNode node, Action<object?> dispatch)
    {
        var toggle = new Switch { IsToggled = Flag(node, "isOn") || Text(node, "isOn") == "true" };
        toggle.Toggled += (_, e) => FireValue(node, "onChange", dispatch, e.Value);
        return toggle;
    }

    private static Slider BuildSlider(StWidgetNode node, Action<object?> dispatch)
    {
        var slider = new Slider
        {
            Minimum = Number(node, "minimum", 0),
            Maximum = Number(node, "maximum", 1),
            Value = Number(node, "value", 0)
        };
        slider.ValueChanged += (_, e) => FireValue(node, "onChange", dispatch, e.NewValue);
        return slider;
    }

    private static CheckBox BuildCheckBox(StWidgetNode node, Action<object?> dispatch)
    {
        var box = new CheckBox { IsChecked = Flag(node, "isChecked") };
        box.CheckedChanged += (_, e) => FireValue(node, "onChange", dispatch, e.Value);
        return box;
    }

    private static ProgressBar BuildProgress(StWidgetNode node)
    {
        var min = Number(node, "minimum", 0);
        var max = Number(node, "maximum", 100);
        var current = Number(node, "current", Number(node, "progress", 0));
        var span = Math.Max(0.0001, max - min);
        return new ProgressBar { Progress = Math.Clamp((current - min) / span, 0, 1) };
    }

    private static Label BuildGaugeLabel(StWidgetNode node)
        => new()
        {
            Text = $"Current: {Number(node, "current", 0)}{Text(node, "unit")}  Desired: {Number(node, "desired", 0)}{Text(node, "unit")}",
            Margin = new Thickness(12)
        };

    private static VerticalStackLayout BuildList(StWidgetNode node, Action<object?> dispatch)
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        if (node.Props.TryGetValue("items", out var raw) && raw is IEnumerable<object?> items)
        {
            foreach (var item in items)
            {
                var row = new Label { Text = item?.ToString() ?? "", Padding = new Thickness(16, 12) };
                var captured = item;
                row.GestureRecognizers.Add(new TapGestureRecognizer
                {
                    Command = new Command(() => FireValue(node, "onSelect", dispatch, captured))
                });
                stack.Add(row);
            }
        }
        return stack;
    }

    private static View BuildFallback(StWidgetNode node, string projectRoot, Action<object?> dispatch)
    {
        if (node.Children.Count == 0)
            return new Label { Text = string.IsNullOrWhiteSpace(Text(node, "text")) ? $"[{node.Kind}]" : Text(node, "text") };
        return BuildStack(node, projectRoot, dispatch, vertical: true);
    }

    private static void ApplyBox(View view, StWidgetNode node)
    {
        if (Brush(node, "backgroundColor") is Color bg) view.BackgroundColor = bg;
        if (TryThickness(node, "margin", out var margin)) view.Margin = margin;
        if (TryThickness(node, "padding", out var padding) && view is Layout layout) layout.Padding = padding;
        if (Number(node, "width", 0) is var w && w > 0) view.WidthRequest = w;
        if (Number(node, "height", 0) is var h && h > 0) view.HeightRequest = h;
        if (node.Props.TryGetValue("opacity", out var opacity) && double.TryParse(opacity?.ToString(), out var o))
            view.Opacity = o;
    }

    private static void WireTap(View view, StWidgetNode node, Action<object?> dispatch)
    {
        if (node.Kind is "Button") return;
        if (node.OnTap is null && !node.Props.ContainsKey("onTap")) return;
        view.GestureRecognizers.Add(new TapGestureRecognizer
        {
            Command = new Command(() => Fire(node, "onTap", dispatch, node.OnTap))
        });
    }

    private static void Fire(StWidgetNode node, string key, Action<object?> dispatch, StBlock? fallback)
    {
        var block = fallback ?? node.Props.GetValueOrDefault(key) as StBlock ?? node.OnTap;
        if (block is null) return;
        var result = block.Parameters.Count == 0 ? block.Value() : block.Value((object?)null);
        if (result is not null && block.Body.Length == 0)
            dispatch(result);
    }

    private static void FireValue(StWidgetNode node, string key, Action<object?> dispatch, object? value)
    {
        if (node.Props.GetValueOrDefault(key) is StBlock block)
        {
            var result = block.Parameters.Count == 0 ? block.Value() : block.Value(value);
            if (result is not null && !block.Body.Contains("dispatch", StringComparison.Ordinal))
                dispatch(result);
            return;
        }
        if (node.Props.GetValueOrDefault(key) is { } msg)
            dispatch(msg);
    }

    private static IEnumerable<StWidgetNode> VisibleChildren(StWidgetNode node)
        => node.Children.Where(c => !IsHidden(c));

    private static StWidgetNode? Child(StWidgetNode node, string prop)
        => node.Props.TryGetValue(prop, out var value) ? value as StWidgetNode : null;

    private static bool IsHidden(StWidgetNode node)
        => node.Props.TryGetValue("visible", out var visible) && visible is false;

    private static bool IsOpen(StWidgetNode node)
        => node.Props.TryGetValue("isOpen", out var open) && open is true;

    private static bool Flag(StWidgetNode node, string key)
        => node.Props.TryGetValue(key, out var value) && value is true;

    private static string Text(StWidgetNode node, string key)
        => node.Props.TryGetValue(key, out var value) && value is not null ? value.ToString() ?? "" : "";

    private static double Number(StWidgetNode node, string key, double fallback)
    {
        if (!node.Props.TryGetValue(key, out var value) || value is null) return fallback;
        return double.TryParse(value.ToString(), System.Globalization.NumberStyles.Any,
            System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : fallback;
    }

    private static Color? Brush(StWidgetNode node, string key)
    {
        var raw = Text(node, key).Trim();
        if (raw.Length == 0) return null;
        try { return Color.FromArgb(raw.StartsWith('#') ? raw : "#" + raw); }
        catch { return null; }
    }

    private static bool TryThickness(StWidgetNode node, string key, out Thickness thickness)
    {
        thickness = default;
        var raw = Text(node, key);
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var parts = raw.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1 && double.TryParse(parts[0], out var all))
        {
            thickness = new Thickness(all);
            return true;
        }
        if (parts.Length == 2 && double.TryParse(parts[0], out var h) && double.TryParse(parts[1], out var v))
        {
            thickness = new Thickness(h, v);
            return true;
        }
        if (parts.Length == 4
            && double.TryParse(parts[0], out var l) && double.TryParse(parts[1], out var t)
            && double.TryParse(parts[2], out var r) && double.TryParse(parts[3], out var b))
        {
            thickness = new Thickness(l, t, r, b);
            return true;
        }
        return false;
    }

    private static string? ResolveAsset(string projectRoot, string source)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;
        var name = Path.GetFileName(source.Split('?')[0]);
        foreach (var candidate in new[]
                 {
                     Path.Combine(projectRoot, source),
                     Path.Combine(projectRoot, "Assets", name),
                     Path.Combine(projectRoot, name)
                 })
        {
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}
