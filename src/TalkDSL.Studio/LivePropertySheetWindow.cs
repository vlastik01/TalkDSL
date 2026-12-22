using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using St2Native.Core.Designer;
using St2Native.Core.Workspace;

namespace TalkDSL.Studio;

/// <summary>
/// Floating property sheet for the widget picked in the Live window.
/// Every commit rewrites one cascade message; the save reloads the workspace and the Live window redraws.
/// </summary>
public sealed class LivePropertySheetWindow : Window
{
    private static readonly IBrush Muted = new SolidColorBrush(Color.Parse("#6E6E73"));
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.Parse("#B00020"));
    private static readonly IBrush ExpressionBrush = new SolidColorBrush(Color.Parse("#5856D6"));

    private readonly SmalltalkWorkspace _workspace;
    private readonly TextBlock _title = new() { FontSize = 15, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _origin = new() { FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _shared = new() { FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly StackPanel _rows = new() { Spacing = 4 };
    private readonly ComboBox _addKey = new() { MinWidth = 150, PlaceholderText = "Add property" };
    private readonly TextBox _addValue = new() { Watermark = "value", MinWidth = 110 };
    private readonly Button _addButton = new() { Content = "Add" };
    private readonly ContentControl _addSwatchHost = new();
    private readonly TextBlock _status = new() { FontSize = 11, TextWrapping = TextWrapping.Wrap };

    private string? _className;
    private string? _selector;
    private int _originIndex = -1;
    private IReadOnlyList<LiveWidgetOption> _options = [];
    private bool _rebuilding;
    private LiveWidgetCallSite? _site;
    private IReadOnlyList<LiveWidgetInvocation>? _chain;
    private bool _copyOnly;
    private bool _settingScope;
    private int _sharedCount;
    private readonly RadioButton _scopeOne = new() { Content = "This one", GroupName = "LiveSheetScope", FontSize = 12 };
    private readonly RadioButton _scopeAll = new() { Content = "All copies", GroupName = "LiveSheetScope", FontSize = 12 };
    private readonly StackPanel _scopeBar = new() { Orientation = Orientation.Horizontal, Spacing = 12, IsVisible = false };

    /// <summary>Opens the method that builds the selected widget in the class browser.</summary>
    public Action<string, string>? OpenMethod { get; set; }

    /// <summary>Raised when the user switches between editing this copy and all copies.</summary>
    public event Action<bool>? ScopeChanged;

    /// <summary>Raised after the selected widget got its own method copy; the argument is the new selector.</summary>
    public event Action<string>? Detached;

    public LivePropertySheetWindow(SmalltalkWorkspace workspace)
    {
        _workspace = workspace;
        Title = "Properties";
        Width = 340;
        Height = 480;
        MinWidth = 280;
        MinHeight = 240;
        ShowInTaskbar = false;
        CanResize = true;

        var openMethod = new Button { Content = "Open method", FontSize = 11, Padding = new Thickness(8, 2) };
        openMethod.Click += (_, _) =>
        {
            if (_className is not null && _selector is not null)
                OpenMethod?.Invoke(_className, _selector);
        };

        var header = new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness(12, 10, 12, 6),
            Children =
            {
                new DockPanel
                {
                    LastChildFill = true,
                    Children = { WithDock(openMethod, Dock.Right), _title }
                },
                _origin,
                _scopeBar,
                _shared
            }
        };
        _scopeBar.Margin = new Thickness(0, 6, 0, 0);
        _scopeBar.Children.Add(new TextBlock { Text = "Change:", FontSize = 12, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center });
        _scopeBar.Children.Add(_scopeOne);
        _scopeBar.Children.Add(_scopeAll);
        _scopeOne.IsCheckedChanged += (_, _) => { if (_scopeOne.IsChecked == true) SetScope(true); };
        _scopeAll.IsCheckedChanged += (_, _) => { if (_scopeAll.IsChecked == true) SetScope(false); };

        _addKey.SelectionChanged += (_, _) => UpdateAddRow();
        _addButton.Click += (_, _) => CommitAdd();
        _addValue.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { CommitAdd(); e.Handled = true; }
        };
        var addRow = new DockPanel
        {
            Margin = new Thickness(12, 6, 12, 4),
            LastChildFill = true,
            Children = { WithDock(_addKey, Dock.Left), WithDock(_addButton, Dock.Right), WithDock(_addSwatchHost, Dock.Right), _addValue }
        };
        _addValue.Margin = new Thickness(6, 0);

        var footer = new StackPanel
        {
            Children =
            {
                new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#D1D1D6")) },
                addRow,
                new Border { Margin = new Thickness(12, 0, 12, 10), Child = _status }
            }
        };

        var root = new DockPanel();
        root.Children.Add(WithDock(header, Dock.Top));
        root.Children.Add(WithDock(footer, Dock.Bottom));
        root.Children.Add(new ScrollViewer
        {
            Content = new Border { Padding = new Thickness(12, 4), Child = _rows },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        });
        Content = root;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        };
    }

    /// <summary>Show the widget at (<paramref name="className"/>, <paramref name="selector"/>, <paramref name="originIndex"/>).</summary>
    /// <param name="chain">Method calls from the nearest caller drawn once down to this widget; null when one copy cannot be singled out.</param>
    /// <param name="isReturnedWidget">The widget is what its method returns, so a lone caller can send it overrides directly.</param>
    public void Load(string className, string selector, int originIndex, int sharedCount,
        IReadOnlyList<LiveWidgetInvocation>? chain, bool isReturnedWidget, bool copyOnly)
    {
        _className = className;
        _selector = selector;
        _originIndex = originIndex;
        _sharedCount = sharedCount;
        _chain = sharedCount > 1 ? chain : null;
        // One step from a caller drawn once: an override at that call is enough, no copied method needed.
        _site = _chain is { Count: 1 } && isReturnedWidget ? _chain[0].Site : null;
        _copyOnly = copyOnly && _chain is not null;

        _scopeBar.IsVisible = sharedCount > 1;
        _scopeAll.Content = $"All {sharedCount}";
        _scopeOne.IsEnabled = _chain is not null;
        ToolTip.SetTip(_scopeOne, _chain is null
            ? $"{selector} draws these in a loop, so one cannot be changed alone."
            : _site is not null ? $"Saved where {_site.ParentSelector} adds this one"
            : $"The first change adds an argument through {string.Join(" → ", _chain.Select(c => c.MethodSelector))} so only this one changes");
        _settingScope = true;
        _scopeOne.IsChecked = _copyOnly;
        _scopeAll.IsChecked = !_copyOnly;
        _settingScope = false;
        UpdateScopeNote();

        SetStatus("", false);
        Reload();
    }

    private void UpdateScopeNote()
    {
        _shared.IsVisible = _sharedCount > 1;
        _shared.Text = _sharedCount <= 1 ? ""
            : CopyOnly && _site is not null ? $"Changes only this one (saved where {_site.ParentSelector} adds it). ● marks values set just here."
            : CopyOnly || _chain is not null
                ? $"Property edits change only this one (via {_chain![^1].MethodSelector}). Switch to All copies only affects the highlight — values still apply to this instance."
                : $"These {_sharedCount} are drawn in a loop; property edits need the shared method.";
    }

    private void SetScope(bool copyOnly)
    {
        if (_settingScope || copyOnly == _copyOnly)
            return;
        _copyOnly = copyOnly && _chain is not null;
        UpdateScopeNote();
        ScopeChanged?.Invoke(_copyOnly);
        SetStatus("", false);
        Reload();
    }

    /// <summary>Re-read the cascade after a save or an external edit.</summary>
    public void Reload()
    {
        if (_className is null || _selector is null)
            return;
        _rebuilding = true;
        try { Rebuild(); }
        finally { _rebuilding = false; }
    }

    private void Rebuild()
    {
        if (_className is null || _selector is null)
            return;
        _rows.Children.Clear();
        var read = Overriding
            ? LiveWidgetSource.TryReadCopy(_workspace, _className, _selector, _originIndex, _site!, out var sheet, out var error)
            : LiveWidgetSource.TryRead(_workspace, _className, _selector, _originIndex, out sheet, out error);
        if (!read)
        {
            _title.Text = "Not editable";
            _origin.Text = $"{_className} >> {_selector}";
            _options = [];
            _addKey.ItemsSource = null;
            UpdateAddRow();
            SetStatus(error ?? "This widget is not in a saved method.", true);
            return;
        }

        _title.Text = sheet.Kind;
        _origin.Text = $"{sheet.ClassName} >> {sheet.Selector}   widget #{sheet.OriginIndex}";

        if (sheet.Properties.Count == 0)
            _rows.Children.Add(new TextBlock { Text = "No properties set. Add one below.", Foreground = Muted, FontSize = 12 });
        foreach (var p in sheet.Properties)
            _rows.Children.Add(p.IsFlag ? FlagRow(p) : ValueRow(p));

        _options = sheet.Options;
        _addKey.ItemsSource = _options.Select(o => o.IsFlag ? o.Key : o.Key + ":").ToList();
        _addKey.SelectedIndex = -1;
        _addValue.Text = "";
        UpdateAddRow();
    }

    private Control ValueRow(LiveWidgetProperty p)
    {
        var label = new TextBlock
        {
            Text = p.Key,
            Width = 120,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontSize = 12
        };
        var box = new TextBox { Text = p.Value, FontSize = 12, MinHeight = 26, Padding = new Thickness(6, 3) };
        if (!p.IsLiteral)
        {
            box.Foreground = ExpressionBrush;
            ToolTip.SetTip(box, "Computed in code. Typing a value replaces the expression.");
        }
        var committed = false;
        void Commit()
        {
            var text = box.Text ?? "";
            if (_rebuilding || committed || text.Trim() == p.Value)
                return;
            committed = true;
            Apply(() => SetValue(p.Key, text),
                text.Trim().Length == 0 ? $"Removed {p.Key}" : $"Set {p.Key}");
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Commit(); e.Handled = true; }
            else if (e.Key == Key.Escape) { box.Text = p.Value; e.Handled = true; }
        };
        box.LostFocus += (_, _) => Commit();

        MarkOverride(label, p);
        var remove = RemoveButton(() =>
            Apply(() => SetValue(p.Key, ""), Overriding ? $"{p.Key} now follows the other copies" : $"Removed {p.Key}"));
        // A call-site override can be dropped; the shared method's own value cannot be removed for one copy there.
        remove.IsVisible = !Overriding || p.IsOverride;

        var row = new DockPanel { LastChildFill = true };
        row.Children.Add(WithDock(label, Dock.Left));
        row.Children.Add(WithDock(remove, Dock.Right));
        if (LiveWidgetSource.IsColorKey(p.Key))
        {
            var swatch = ColorSwatch(LiveWidgetSource.LiteralColorText(p.Value), hex =>
                Apply(() => SetValue(p.Key, hex), $"Set {p.Key}"));
            row.Children.Add(WithDock(swatch, Dock.Right));
        }
        row.Children.Add(box);
        return row;
    }

    /// <summary>A swatch that opens a palette; <paramref name="pick"/> gets <c>#RRGGBB</c> when the palette closes on a new color.</summary>
    private static Button ColorSwatch(string? current, Action<string> pick)
    {
        Color? initial = current is not null && Color.TryParse(current, out var parsed) ? parsed : null;
        var chip = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(4),
            BorderBrush = new SolidColorBrush(Color.Parse("#8E8E93")),
            BorderThickness = new Thickness(1),
            Background = initial is { } c ? new SolidColorBrush(c) : Brushes.Transparent,
            Child = initial is null
                ? new TextBlock { Text = "ƒ", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = ExpressionBrush }
                : null
        };
        var view = new ColorView
        {
            Color = initial ?? Colors.White,
            IsAlphaEnabled = false,
            IsAlphaVisible = false,
            Width = 300,
            Height = 380
        };
        var flyout = new Flyout { Content = view, Placement = PlacementMode.BottomEdgeAlignedRight };
        var button = new Button
        {
            Content = chip,
            Padding = new Thickness(4),
            Margin = new Thickness(4, 0, 0, 0),
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            Flyout = flyout
        };
        ToolTip.SetTip(button, initial is null ? "Pick a color (replaces the expression)" : "Pick a color");
        var changed = false;
        view.ColorChanged += (_, _) => changed = true;
        flyout.Opened += (_, _) => changed = false;
        flyout.Closed += (_, _) =>
        {
            if (!changed)
                return;
            var chosen = view.Color;
            chip.Background = new SolidColorBrush(chosen);
            pick($"#{chosen.R:X2}{chosen.G:X2}{chosen.B:X2}");
        };
        return button;
    }

    private Control FlagRow(LiveWidgetProperty p)
    {
        var flag = p.Key;
        var check = new CheckBox { Content = flag, IsChecked = true, FontSize = 12 };
        if (Overriding && !p.IsOverride)
        {
            check.IsEnabled = false;
            ToolTip.SetTip(check, "Set by the shared method for every copy. Switch to all copies to turn it off.");
        }
        MarkOverride(check, p);
        check.IsCheckedChanged += (_, _) =>
            Apply(() => SetFlag(flag, check.IsChecked == true),
                check.IsChecked == true ? $"Turned on {flag}" : $"Turned off {flag}");
        return check;
    }

    private bool CopyOnly => _copyOnly && _chain is not null;

    /// <summary>Edits go to the call-site cascade of the one caller (no copied method).</summary>
    private bool Overriding => CopyOnly && _site is not null;

    /// <summary>Copy the shared methods for this widget (flags / fallback) before its first own edit.</summary>
    private string? EnsureOwnCopy()
    {
        if (!CopyOnly || Overriding)
            return null;
        if (!LiveWidgetSource.TryDetach(_workspace, _chain!, out var newSelector, out var err))
            return err ?? "Could not copy the method.";
        _selector = newSelector;
        _chain = null;
        _site = null;
        _copyOnly = false;
        _sharedCount = 1;
        _scopeBar.IsVisible = false;
        UpdateScopeNote();
        Detached?.Invoke(newSelector);
        return null;
    }

    /// <summary>Thread a new argument down from the unique caller so only this copy gets the value.</summary>
    private string? SpecializeValue(string key, string value)
    {
        if (!LiveWidgetSource.TrySpecializeProperty(
                _workspace, _chain!, _originIndex, key, value, out var newSelector, out var err))
            return err ?? "Could not specialize this copy.";
        _selector = newSelector;
        _chain = null;
        _site = null;
        _copyOnly = false;
        _sharedCount = 1;
        _scopeBar.IsVisible = false;
        UpdateScopeNote();
        Detached?.Invoke(newSelector);
        return null;
    }

    private static void MarkOverride(Control control, LiveWidgetProperty p)
    {
        if (!p.IsOverride)
            return;
        control.SetValue(TextBlock.FontWeightProperty, FontWeight.SemiBold);
        if (control is TextBlock label)
            label.Text = "● " + label.Text;
        ToolTip.SetTip(control, "Set for this copy only");
    }

    private string? SetValue(string key, string value)
    {
        // Several on-screen copies with a known call path: thread an argument for this instance only.
        if (_sharedCount > 1 && _chain is not null)
            return SpecializeValue(key, value);
        // True loop (no unique caller): refuse single-copy claims; still allow editing the shared method.
        if (_sharedCount > 1 && _chain is null && _copyOnly)
            return "This widget is drawn in a loop, so one copy can't be changed alone. Switch to All copies, or open the method.";
        string? err;
        var ok = Overriding
            ? LiveWidgetSource.TrySetCopy(_workspace, _site!, key, value, out err)
            : LiveWidgetSource.TrySet(_workspace, _className!, _selector!, _originIndex, key, value, out err);
        return ok ? null : err ?? "Could not save.";
    }

    private string? SetFlag(string flag, bool enabled)
    {
        if (EnsureOwnCopy() is { } copyError)
            return copyError;
        string? err;
        var ok = Overriding
            ? LiveWidgetSource.TrySetFlagCopy(_workspace, _site!, flag, enabled, out err)
            : LiveWidgetSource.TrySetFlag(_workspace, _className!, _selector!, _originIndex, flag, enabled, out err);
        return ok ? null : err ?? "Could not save.";
    }

    private static Button RemoveButton(Action onClick)
    {
        var b = new Button
        {
            Content = "✕",
            FontSize = 11,
            Padding = new Thickness(6, 2),
            Margin = new Thickness(4, 0, 0, 0),
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(b, "Remove this property");
        b.Click += (_, _) => onClick();
        return b;
    }

    private LiveWidgetOption? SelectedOption()
        => _addKey.SelectedIndex >= 0 && _addKey.SelectedIndex < _options.Count ? _options[_addKey.SelectedIndex] : null;

    private void UpdateAddRow()
    {
        var option = SelectedOption();
        _addKey.IsEnabled = _options.Count > 0;
        _addValue.IsEnabled = option is { IsFlag: false };
        _addButton.IsEnabled = option is not null;
        ToolTip.SetTip(_addKey, option?.Summary);
        _addSwatchHost.Content = option is { IsFlag: false } && LiveWidgetSource.IsColorKey(option.Key)
            ? ColorSwatch(null, hex => { _addValue.Text = hex; CommitAdd(); })
            : null;
        _addValue.Watermark = option is null ? "value"
            : option.IsFlag ? "(flag)"
            : option.Key.EndsWith("Color", StringComparison.Ordinal) || option.Key == "color" ? "#RRGGBB or #name"
            : "value";
    }

    private void CommitAdd()
    {
        var option = SelectedOption();
        if (option is null)
            return;
        if (option.IsFlag)
        {
            Apply(() => SetFlag(option.Key, true),
                $"Turned on {option.Key}");
            return;
        }
        var value = _addValue.Text ?? "";
        if (value.Trim().Length == 0)
        {
            SetStatus($"Type a value for {option.Key}.", true);
            return;
        }
        Apply(() => SetValue(option.Key, value),
            $"Added {option.Key}");
    }

    /// <summary>Run one source edit. <paramref name="edit"/> returns an error message, or null when saved.</summary>
    private void Apply(Func<string?> edit, string done)
    {
        if (_className is null || _selector is null)
            return;
        string? error;
        try { error = edit(); }
        catch (Exception ex) { error = ex.Message; }
        if (error is not null)
        {
            SetStatus(error, true);
            return;
        }
        Reload();
        SetStatus(done, false);
    }

    private void SetStatus(string text, bool isError)
    {
        _status.Text = text;
        _status.Foreground = isError ? ErrorBrush : Muted;
    }

    private static T WithDock<T>(T control, Dock dock) where T : Control
    {
        DockPanel.SetDock(control, dock);
        return control;
    }
}
