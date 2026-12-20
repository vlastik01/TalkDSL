using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using SmalltalkBrowser.ViewModels;
using St2Native.Core.Designer;
using St2Native.Core.Interpreter;

namespace SmalltalkBrowser;

public static class DesignerCanvasRenderer
{
    private static readonly IBrush SelectedBorderBrush = new SolidColorBrush(Color.Parse("#89B4FA"));
    private static readonly IBrush SelectedBgTint = new SolidColorBrush(Color.FromArgb(28, 137, 180, 250));
    private static readonly IBrush ContainerGuideBrush = new SolidColorBrush(Color.FromArgb(90, 127, 132, 156));
    private static readonly IBrush TagBgBrush = new SolidColorBrush(Color.Parse("#89B4FA"));
    private static readonly IBrush TagFgBrush = new SolidColorBrush(Color.Parse("#11111B"));

    public static Control Render(VisualDesignerViewModel vm)
    {
        if (vm.RootNode is null)
        {
            // When viewing a dynamic override (e.g. `super view:`), still show a read-only live preview if possible.
            if (vm.IsDynamicOverride && !string.IsNullOrWhiteSpace(vm.SelectedAppName))
            {
                var fallback = TryRenderLiveRuntimeView(vm);
                if (fallback is not null)
                    return fallback;
            }

            return new TextBlock
            {
                Text = vm.DesignerBanner,
                Foreground = new SolidColorBrush(Color.Parse("#A6ADC8")),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(16)
            };
        }

        var dispatchBlock = new DesignerDispatchBlock(
            vm.Workspace.Interpreter,
            msg =>
            {
                if (vm.IsInteractiveMode)
                    vm.DispatchInteractiveMessage(msg);
            });

        var evalEnv = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["model"] = vm.PreviewModel,
            ["dispatch"] = dispatchBlock
        };

        using (vm.Workspace.Interpreter.Debugger.Suspend())
        {
            return BuildNodeControl(vm.RootNode, vm, evalEnv);
        }
    }

    private static Control? TryRenderLiveRuntimeView(VisualDesignerViewModel vm)
    {
        try
        {
            using (vm.Workspace.Interpreter.Debugger.Suspend())
            {
                var inst = vm.Workspace.Interpreter.Instantiate(vm.SelectedAppName!);
                var noop = new DesignerDispatchBlock(vm.Workspace.Interpreter, _ => { });
                var raw = vm.Workspace.Interpreter.SendMessage(inst, "view:dispatch:", vm.PreviewModel, noop);
                if (raw is StWidgetNode stNode)
                {
                    return new StackPanel
                    {
                        Spacing = 8,
                        Children =
                        {
                            new Border
                            {
                                Background = new SolidColorBrush(Color.Parse("#313244")),
                                CornerRadius = new CornerRadius(4),
                                Padding = new Thickness(8, 4),
                                Child = new TextBlock
                                {
                                    Text = "Read-only live preview (dynamic super view: override)",
                                    FontSize = 11,
                                    Foreground = new SolidColorBrush(Color.Parse("#F9E2AF"))
                                }
                            },
                            BuildRuntimeWidgetPreview(stNode)
                        }
                    };
                }
            }
        }
        catch
        {
        }
        return null;
    }

    private static Control BuildNodeControl(
        DesignerWidgetNode node,
        VisualDesignerViewModel vm,
        Dictionary<string, object?> evalEnv)
    {
        object? Eval(string propKey)
        {
            var rawExpr = node.GetProp(propKey);
            if (string.IsNullOrWhiteSpace(rawExpr)) return null;
            try
            {
                return vm.Workspace.Interpreter.Evaluate(rawExpr, evalEnv);
            }
            catch
            {
                return rawExpr;
            }
        }

        string EvalString(string propKey, string fallback)
        {
            var val = Eval(propKey);
            if (val is null) return fallback;
            if (val is StSymbol sym) return sym.Name;
            return val.ToString() ?? fallback;
        }

        double EvalDouble(string propKey, double fallback)
            => TryEvalDouble(propKey, out var d) ? d : fallback;

        bool TryEvalDouble(string propKey, out double value)
        {
            var raw = Eval(propKey);
            if (raw is not null)
            {
                try
                {
                    value = Convert.ToDouble(raw);
                    return true;
                }
                catch
                {
                }
            }
            value = 0;
            return false;
        }

        Control control;
        bool handlesOwnBoxStyles = false;
        bool interactive = vm.IsInteractiveMode;

        switch (node.Kind)
        {
            case "VerticalStack":
            {
                var sp = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Spacing = EvalDouble("spacing", 8)
                };
                ApplyStackAlignment(sp, Eval("alignment"), isVertical: true);
                foreach (var child in node.Children)
                    sp.Children.Add(BuildNodeControl(child, vm, evalEnv));
                if (node.Children.Count == 0 && !interactive)
                    sp.Children.Add(MakeEmptyContainerHint("Empty VerticalStack"));
                control = sp;
                break;
            }
            case "HorizontalStack":
            {
                var sp = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = EvalDouble("spacing", 8)
                };
                ApplyStackAlignment(sp, Eval("alignment"), isVertical: false);
                foreach (var child in node.Children)
                    sp.Children.Add(BuildNodeControl(child, vm, evalEnv));
                if (node.Children.Count == 0 && !interactive)
                    sp.Children.Add(MakeEmptyContainerHint("Empty HorizontalStack"));
                control = sp;
                break;
            }
            case "ResponsiveStack":
            {
                var (vpW, _) = vm.GetViewportBounds();
                var bp = EvalDouble("breakpoint", 600);
                var isVert = vpW.HasValue && vpW.Value < bp;
                var sp = new StackPanel
                {
                    Orientation = isVert ? Orientation.Vertical : Orientation.Horizontal,
                    Spacing = EvalDouble("spacing", 8)
                };
                foreach (var child in node.Children)
                    sp.Children.Add(BuildNodeControl(child, vm, evalEnv));
                if (node.Children.Count == 0 && !interactive)
                    sp.Children.Add(MakeEmptyContainerHint("Empty ResponsiveStack"));
                control = sp;
                break;
            }
            case "Card":
            {
                var sp = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Spacing = EvalDouble("spacing", 8)
                };
                foreach (var child in node.Children)
                    sp.Children.Add(BuildNodeControl(child, vm, evalEnv));
                if (node.Children.Count == 0 && !interactive)
                    sp.Children.Add(MakeEmptyContainerHint("Empty Card"));
                control = new Border
                {
                    Background = ParseBrush(Eval("backgroundColor")) ?? new SolidColorBrush(Color.Parse("#1E1E2E")),
                    Padding = new Thickness(EvalDouble("padding", 16)),
                    CornerRadius = new CornerRadius(EvalDouble("cornerRadius", 10)),
                    BorderBrush = new SolidColorBrush(Color.Parse("#45475A")),
                    BorderThickness = new Thickness(1),
                    Child = sp
                };
                handlesOwnBoxStyles = true;
                break;
            }
            case "ScrollView":
            {
                var orient = Eval("orientation")?.ToString()?.TrimStart('#');
                var isHoriz = string.Equals(orient, "horizontal", StringComparison.OrdinalIgnoreCase);
                var sp = new StackPanel
                {
                    Orientation = isHoriz ? Orientation.Horizontal : Orientation.Vertical,
                    Spacing = EvalDouble("spacing", 8)
                };
                foreach (var child in node.Children)
                    sp.Children.Add(BuildNodeControl(child, vm, evalEnv));
                if (node.Children.Count == 0 && !interactive)
                    sp.Children.Add(MakeEmptyContainerHint("Empty ScrollView"));
                control = new ScrollViewer
                {
                    HorizontalScrollBarVisibility = isHoriz
                        ? Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
                        : Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = isHoriz
                        ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
                        : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                    Content = sp
                };
                break;
            }
            case "Flyout":
            {
                var paneWidth = EvalDouble("paneWidth", 250);
                var isOpen = Eval("isOpen") is true;
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition(isOpen ? new GridLength(paneWidth) : new GridLength(0)));
                grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                if (node.Children.Count > 0 && !string.IsNullOrEmpty(node.Children[0].Kind))
                {
                    var pane = new Border
                    {
                        Background = new SolidColorBrush(Color.Parse("#1E1E2E")),
                        Child = BuildNodeControl(node.Children[0], vm, evalEnv),
                        IsVisible = isOpen
                    };
                    Grid.SetColumn(pane, 0);
                    grid.Children.Add(pane);
                }
                else if (!interactive)
                {
                    var hint = MakeEmptyContainerHint("Empty flyout");
                    Grid.SetColumn(hint, 0);
                    grid.Children.Add(hint);
                }
                if (node.Children.Count > 1 && !string.IsNullOrEmpty(node.Children[1].Kind))
                {
                    var detail = BuildNodeControl(node.Children[1], vm, evalEnv);
                    Grid.SetColumn(detail, 1);
                    grid.Children.Add(detail);
                }
                else if (!interactive)
                {
                    var hint = MakeEmptyContainerHint("Empty detail");
                    Grid.SetColumn(hint, 1);
                    grid.Children.Add(hint);
                }
                control = grid;
                break;
            }
            case "Label":
            {
                var tb = new TextBlock
                {
                    Text = EvalString("text", "Label"),
                    FontSize = EvalDouble("fontSize", 16),
                    FontWeight = node.HasFlag("bold") ? FontWeight.Bold : FontWeight.Normal,
                    FontStyle = node.HasFlag("italic") ? FontStyle.Italic : FontStyle.Normal,
                    TextWrapping = TextWrapping.Wrap
                };
                var fg = ParseBrush(Eval("foregroundColor") ?? Eval("color"));
                if (fg is not null) tb.Foreground = fg;
                control = tb;
                break;
            }
            case "Button":
            {
                // Border-based — Fluent Button :pointerover hides custom fills.
                var bgBrush = ParseBrush(Eval("backgroundColor")) ?? Brushes.Transparent;
                var fgBrush = ParseBrush(Eval("foregroundColor") ?? Eval("color"))
                    ?? new SolidColorBrush(Color.Parse("#007AFF"));
                var isTransparent = bgBrush == Brushes.Transparent ||
                    (bgBrush is SolidColorBrush tscb && tscb.Color.A < 8);
                var hoverBg = isTransparent
                    ? (IBrush)new SolidColorBrush(Color.Parse("#F2F2F7"))
                    : DarkenBrush(bgBrush, 0.12);
                var label = new TextBlock
                {
                    Text = EvalString("text", "Button"),
                    Foreground = fgBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false
                };
                var btn = new Border
                {
                    Background = bgBrush,
                    Child = label,
                    Cursor = interactive
                        ? new Cursor(StandardCursorType.Hand)
                        : Cursor.Default,
                    IsHitTestVisible = interactive
                };
                if (TryEvalDouble("padding", out var pad)) btn.Padding = new Thickness(pad);
                if (TryEvalDouble("cornerRadius", out var cr)) btn.CornerRadius = new CornerRadius(cr);
                if (interactive && Eval("onTap") is StBlock tapBlock)
                {
                    btn.PointerEntered += (_, _) => btn.Background = hoverBg;
                    btn.PointerExited += (_, _) => btn.Background = bgBrush;
                    btn.PointerReleased += (_, e) =>
                    {
                        btn.Background = btn.IsPointerOver ? hoverBg : bgBrush;
                        if (e.InitialPressMouseButton == MouseButton.Left)
                            tapBlock.Value();
                        e.Handled = true;
                    };
                }

                control = btn;
                handlesOwnBoxStyles = true;
                break;
            }
            case "TextField":
            {
                var tb = new TextBox
                {
                    Text = EvalString("text", ""),
                    Watermark = EvalString("placeholder", ""),
                    MinWidth = 140,
                    IsHitTestVisible = interactive
                };
                var bg = ParseBrush(Eval("backgroundColor"));
                if (bg is not null) tb.Background = bg;
                var fg = ParseBrush(Eval("foregroundColor") ?? Eval("color"));
                if (fg is not null) tb.Foreground = fg;

                if (interactive && Eval("onChange") is StBlock changeBlock)
                {
                    var lastDispatched = tb.Text ?? "";
                    tb.TextChanged += (_, _) =>
                    {
                        var now = tb.Text ?? "";
                        if (string.Equals(now, lastDispatched, StringComparison.Ordinal))
                            return;
                        lastDispatched = now;
                        changeBlock.Value(now);
                    };
                }

                control = tb;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Switch":
            {
                var rawOn = Eval("isOn");
                var isOn = rawOn is true || (rawOn is string s && bool.TryParse(s, out var parsed) && parsed);
                var ts = new ToggleSwitch
                {
                    IsChecked = isOn,
                    IsHitTestVisible = interactive
                };
                var label = EvalString("text", "");
                if (!string.IsNullOrEmpty(label))
                {
                    ts.OnContent = label;
                    ts.OffContent = label;
                }
                var fg = ParseBrush(Eval("foregroundColor") ?? Eval("color"));
                if (fg is not null) ts.Foreground = fg;

                if (interactive && Eval("onChange") is StBlock changeBlock)
                    ts.IsCheckedChanged += (_, _) => changeBlock.Value(ts.IsChecked == true);

                control = ts;
                handlesOwnBoxStyles = true;
                break;
            }
            case "ListView":
            {
                var sp = new StackPanel { Spacing = 0 };
                var selected = Eval("selectedItem")?.ToString();
                var onSelect = Eval("onSelect") ?? Eval("onTap");
                if (Eval("items") is IEnumerable<object?> items)
                {
                    var list = items.ToList();
                    for (var i = 0; i < list.Count; i++)
                    {
                        var it = list[i];
                        var label = it?.ToString() ?? "";
                        var rowSelected = !string.IsNullOrEmpty(selected) &&
                            string.Equals(label, selected, StringComparison.Ordinal);
                        var idleBg = new SolidColorBrush(Color.Parse(rowSelected ? "#D1D1D6" : "#FFFFFF"));
                        var hoverBg = new SolidColorBrush(Color.Parse(rowSelected ? "#C7C7CC" : "#F2F2F7"));
                        var row = new Border
                        {
                            Background = idleBg,
                            BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
                            BorderThickness = new Thickness(0, 0, 0, i == list.Count - 1 ? 0 : 1),
                            Padding = new Thickness(16, 12),
                            MinHeight = 44,
                            HorizontalAlignment = HorizontalAlignment.Stretch,
                            Child = new TextBlock
                            {
                                Text = label,
                                FontSize = 17,
                                Foreground = new SolidColorBrush(Color.Parse("#1C1C1E")),
                                VerticalAlignment = VerticalAlignment.Center
                            }
                        };
                        if (interactive)
                        {
                            row.Cursor = new Cursor(StandardCursorType.Hand);
                            row.PointerEntered += (_, _) => row.Background = hoverBg;
                            row.PointerExited += (_, _) => row.Background = idleBg;
                            if (onSelect is StBlock selectBlock)
                            {
                                var captured = it;
                                row.PointerReleased += (_, e) =>
                                {
                                    row.Background = row.IsPointerOver ? hoverBg : idleBg;
                                    if (e.InitialPressMouseButton == MouseButton.Left)
                                        selectBlock.Value(captured);
                                    e.Handled = true;
                                };
                            }
                        }
                        sp.Children.Add(row);
                    }
                }
                if (sp.Children.Count == 0 && !interactive)
                    sp.Children.Add(MakeEmptyContainerHint("ListView (0 items)"));
                control = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#FFFFFF")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
                    BorderThickness = new Thickness(0, 1, 0, 1),
                    ClipToBounds = true,
                    Child = sp
                };
                handlesOwnBoxStyles = true;
                break;
            }
            case "Image":
            {
                var src = EvalString("source", "image");
                control = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#313244")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#585B70")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 8),
                    Child = new TextBlock
                    {
                        Text = $"[Image: {src}]",
                        Foreground = new SolidColorBrush(Color.Parse("#A6ADC8")),
                        FontSize = 12
                    }
                };
                break;
            }
            case "Spacer":
            {
                var minLen = EvalDouble("minLength", 12);
                control = new Border
                {
                    MinWidth = minLen,
                    MinHeight = minLen,
                    Background = interactive ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(30, 166, 227, 161))
                };
                break;
            }
            default:
                control = new TextBlock { Text = $"[{node.Kind}]" };
                break;
        }

        Control styled = control;
        if (!handlesOwnBoxStyles)
        {
            var bg = ParseBrush(Eval("backgroundColor"));
            var hasPad = TryEvalDouble("padding", out var pad);
            var hasCr = TryEvalDouble("cornerRadius", out var cr);
            if (bg is not null || hasPad || hasCr)
            {
                var wrapper = new Border { Child = control };
                if (bg is not null) wrapper.Background = bg;
                if (hasPad) wrapper.Padding = new Thickness(pad);
                if (hasCr) wrapper.CornerRadius = new CornerRadius(cr);
                styled = wrapper;
            }
        }

        if (TryEvalDouble("width", out var width)) styled.Width = width;
        if (TryEvalDouble("height", out var height)) styled.Height = height;
        if (TryEvalDouble("opacity", out var opacity)) styled.Opacity = Math.Clamp(opacity, 0.0, 1.0);

        if (interactive)
            return styled;

        // Design Mode: wrap with clickable selection frame + widget tag badge when selected.
        bool isSelected = vm.SelectedNode?.Id == node.Id;
        var container = new Panel();
        var frame = new Border
        {
            Child = styled,
            Padding = node.IsContainer ? new Thickness(3) : new Thickness(2),
            CornerRadius = new CornerRadius(4),
            BorderThickness = isSelected ? new Thickness(2) : (node.IsContainer ? new Thickness(1) : new Thickness(0)),
            BorderBrush = isSelected ? SelectedBorderBrush : (node.IsContainer ? ContainerGuideBrush : Brushes.Transparent),
            Background = isSelected ? SelectedBgTint : Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand)
        };

        var capturedId = node.Id;
        frame.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            vm.SelectNodeById(capturedId);
            e.Handled = true;
        }, RoutingStrategies.Bubble);

        container.Children.Add(frame);

        if (isSelected)
        {
            var badge = new Border
            {
                Background = TagBgBrush,
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 1),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Child = new TextBlock
                {
                    Text = node.Kind,
                    FontSize = 10,
                    FontWeight = FontWeight.Bold,
                    Foreground = TagFgBrush
                }
            };
            container.Children.Add(badge);
        }

        return container;
    }

    private static Control MakeEmptyContainerHint(string text) => new TextBlock
    {
        Text = text,
        FontSize = 11,
        FontStyle = FontStyle.Italic,
        Foreground = new SolidColorBrush(Color.Parse("#6C7086")),
        Margin = new Thickness(6)
    };

    private static Control BuildRuntimeWidgetPreview(StWidgetNode node)
    {
        if (node.Kind is "VerticalStack" or "Card" or "ScrollView")
        {
            var sp = new StackPanel { Orientation = Orientation.Vertical, Spacing = 8 };
            foreach (var c in node.Children) sp.Children.Add(BuildRuntimeWidgetPreview(c));
            return sp;
        }
        if (node.Kind is "HorizontalStack" or "ResponsiveStack")
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var c in node.Children) sp.Children.Add(BuildRuntimeWidgetPreview(c));
            return sp;
        }
        if (node.Kind == "Flyout")
        {
            var isOpen = node.Props.TryGetValue("isOpen", out var open) && open is true;
            var paneWidth = 250.0;
            if (node.Props.TryGetValue("paneWidth", out var widthRaw) && widthRaw is not null)
            {
                try { paneWidth = Convert.ToDouble(widthRaw); } catch { paneWidth = 250; }
            }
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition(isOpen ? new GridLength(paneWidth) : new GridLength(0)));
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            if (node.Children.Count > 0 && !string.IsNullOrEmpty(node.Children[0].Kind))
            {
                var pane = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#1E1E2E")),
                    Child = BuildRuntimeWidgetPreview(node.Children[0]),
                    IsVisible = isOpen,
                    IsHitTestVisible = false
                };
                Grid.SetColumn(pane, 0);
                grid.Children.Add(pane);
            }
            if (node.Children.Count > 1 && !string.IsNullOrEmpty(node.Children[1].Kind))
            {
                var detail = BuildRuntimeWidgetPreview(node.Children[1]);
                Grid.SetColumn(detail, 1);
                grid.Children.Add(detail);
            }
            return grid;
        }
        if (node.Kind == "Label")
            return new TextBlock { Text = node.Props.TryGetValue("text", out var t) ? t?.ToString() ?? "" : "" };
        if (node.Kind == "Button")
            return new Button { Content = node.Props.TryGetValue("text", out var t) ? t?.ToString() ?? "Button" : "Button", IsHitTestVisible = false };
        if (node.Kind == "Switch")
            return new ToggleSwitch { IsChecked = node.Props.TryGetValue("isOn", out var v) && v is true, IsHitTestVisible = false };
        return new TextBlock { Text = $"[{node.Kind}]" };
    }

    private static IBrush DarkenBrush(IBrush brush, double amount)
    {
        if (brush is not SolidColorBrush scb) return brush;
        var c = scb.Color;
        byte Darken(byte channel) => (byte)Math.Clamp((int)(channel * (1.0 - amount)), 0, 255);
        return new SolidColorBrush(Color.FromArgb(c.A, Darken(c.R), Darken(c.G), Darken(c.B)));
    }

    private static IBrush? ParseBrush(object? value)
    {
        if (value is null) return null;
        var raw = value is StSymbol sym ? sym.Name : value.ToString();
        if (string.IsNullOrWhiteSpace(raw)) return null;
        raw = raw.Trim().Trim('\'');
        if (Color.TryParse(raw, out var color))
            return new SolidColorBrush(color);
        if (!raw.StartsWith('#') && Color.TryParse("#" + raw, out color))
            return new SolidColorBrush(color);
        return null;
    }

    private static void ApplyStackAlignment(StackPanel sp, object? rawVal, bool isVertical)
    {
        var raw = rawVal is StSymbol sym ? sym.Name : rawVal?.ToString()?.TrimStart('#');
        if (string.IsNullOrWhiteSpace(raw)) return;

        if (isVertical)
        {
            sp.HorizontalAlignment = raw.ToLowerInvariant() switch
            {
                "leading" or "start" or "left" => HorizontalAlignment.Left,
                "center" => HorizontalAlignment.Center,
                "trailing" or "end" or "right" => HorizontalAlignment.Right,
                "stretch" => HorizontalAlignment.Stretch,
                _ => sp.HorizontalAlignment
            };
        }
        else
        {
            sp.VerticalAlignment = raw.ToLowerInvariant() switch
            {
                "top" or "start" => VerticalAlignment.Top,
                "center" => VerticalAlignment.Center,
                "bottom" or "end" => VerticalAlignment.Bottom,
                "stretch" => VerticalAlignment.Stretch,
                _ => sp.VerticalAlignment
            };
        }
    }

    private sealed class DesignerDispatchBlock : StBlock
    {
        private readonly Action<object?> _onDispatch;
        public DesignerDispatchBlock(SmalltalkInterpreter interp, Action<object?> onDispatch)
            : base(new List<string> { "msg" }, "", new Dictionary<string, object?>(), interp)
            => _onDispatch = onDispatch;

        public override object? Value(params object?[] args)
        {
            _onDispatch(args.ElementAtOrDefault(0));
            return null;
        }
    }
}
