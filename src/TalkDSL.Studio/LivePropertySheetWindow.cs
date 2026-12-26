using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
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
    private readonly StackPanel _chatLog = new() { Spacing = 6 };
    private readonly ScrollViewer _chatScroll = new()
    {
        Height = 132,
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
    };
    private readonly TextBox _chatInput = new()
    {
        Watermark = "Ask to edit this widget…",
        FontSize = 12,
        MinHeight = 28,
        Padding = new Thickness(8, 4)
    };
    private readonly Button _chatSend = new() { Content = "Send", FontSize = 12, Padding = new Thickness(10, 4) };
    private readonly TextBox _apiKeyBox = new()
    {
        Watermark = "Your OpenAI API key",
        PasswordChar = '•',
        FontSize = 12,
        MinHeight = 28,
        Padding = new Thickness(8, 4)
    };
    private readonly TextBox _modelBox = new()
    {
        Watermark = "model",
        FontSize = 12,
        MinHeight = 28,
        Width = 120,
        Padding = new Thickness(8, 4)
    };
    private readonly Button _saveKey = new() { Content = "Save key", FontSize = 12, Padding = new Thickness(10, 4) };
    private readonly ComboBox _providerBox = new() { MinWidth = 140, FontSize = 12 };
    private readonly ComboBox _cursorModelBox = new() { MinWidth = 140, FontSize = 12 };
    private readonly DockPanel _openAiRow = new() { LastChildFill = true, Margin = new Thickness(12, 0, 12, 4) };
    private readonly DockPanel _cursorRow = new() { LastChildFill = true, Margin = new Thickness(12, 0, 12, 4) };
    private readonly TextBlock _agentTitle = new()
    {
        FontSize = 11,
        FontWeight = FontWeight.SemiBold,
        Foreground = Muted,
        Margin = new Thickness(12, 8, 12, 4)
    };
    private LiveWidgetSheet? _sheet;
    private string? _chatTarget;
    private readonly StudioAgentSettings _agentSettings = StudioAgentSettings.Load();
    private readonly List<JsonNode> _agentConversation = [];
    private IReadOnlyList<LiveWidgetProperty> _originalProperties = [];
    private bool _originalCaptured;
    private static readonly HttpClient AgentHttp = new() { Timeout = TimeSpan.FromSeconds(60) };
    private bool _agentBusy;
    private bool _cursorReady;
    private string? _cursorSessionId;

    private string? _className;
    private string? _selector;
    private int _originIndex = -1;
    private IReadOnlyList<LiveWidgetOption> _options = [];
    /// <summary>Editor of each property row, so picking a set property in the dropdown can jump to it.</summary>
    private readonly Dictionary<string, Control> _rowEditors = new(StringComparer.Ordinal);
    private bool _rebuilding;
    private LiveWidgetCallSite? _site;
    private IReadOnlyList<LiveWidgetInvocation>? _chain;
    private bool _copyOnly;
    private bool _settingScope;
    private int _sharedCount;
    /// <summary>Call path used to follow parameter values to the caller that writes them (any copy count).</summary>
    private IReadOnlyList<LiveWidgetInvocation>? _traceChain;
    private LiveWidgetCallSite? _traceSite;
    private readonly RadioButton _scopeOne = new() { Content = "Only this one", GroupName = "LiveSheetScope", FontSize = 12 };
    private readonly RadioButton _scopeAll = new() { Content = "Where it's written", GroupName = "LiveSheetScope", FontSize = 12 };

    /// <summary>How many on-screen copies a method (class, selector) draws, so each row can say how far an edit reaches.</summary>
    public Func<string, string, int>? CopiesOf { get; set; }

    /// <summary>Values the app's <c>styles</c> rules give the selected widget, read from the last render.</summary>
    public Func<IReadOnlyList<LiveStyledValue>>? StyledValues { get; set; }

    /// <summary>The app class whose <c>styles</c> method holds the rules.</summary>
    public string? AppClassName { get; set; }

    /// <summary>True while a value box has focus, so a redraw does not rebuild the row being typed in.</summary>
    public bool IsEditingText => FocusManager?.GetFocusedElement() is TextBox;
    private readonly StackPanel _scopeBar = new() { Orientation = Orientation.Horizontal, Spacing = 12, IsVisible = false };

    /// <summary>Opens the method that builds the selected widget in the class browser.</summary>
    public Action<string, string>? OpenMethod { get; set; }

    /// <summary>Raised when the user switches between editing this copy and all copies.</summary>
    public event Action<bool>? ScopeChanged;

    /// <summary>Raised after the selected widget got its own method copy; the argument is the new selector.</summary>
    public event Action<string>? Detached;

    /// <summary>Raised after a helper call was replaced by its widgets; the argument says what moved where.</summary>
    public event Action<string>? Flattened;

    private readonly Button _flatten = new() { FontSize = 11, Padding = new Thickness(8, 2), IsVisible = false };

    public LivePropertySheetWindow(SmalltalkWorkspace workspace)
    {
        _workspace = workspace;
        Title = "Properties";
        Width = 380;
        Height = 680;
        MinWidth = 300;
        MinHeight = 360;
        ShowInTaskbar = false;
        CanResize = true;

        var openMethod = new Button { Content = "Open method", FontSize = 11, Padding = new Thickness(8, 2) };
        openMethod.Click += (_, _) =>
        {
            if (_className is not null && _selector is not null)
                OpenMethod?.Invoke(_className, _selector);
        };

        _flatten.Margin = new Thickness(0, 0, 6, 0);
        _flatten.Click += (_, _) => FlattenOutermostCall();

        var header = new StackPanel
        {
            Spacing = 2,
            Margin = new Thickness(12, 10, 12, 6),
            Children =
            {
                new DockPanel
                {
                    LastChildFill = true,
                    Children = { WithDock(openMethod, Dock.Right), WithDock(_flatten, Dock.Right), _title }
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

        _addKey.SelectionChanged += (_, _) =>
        {
            if (SelectedOption() is { } picked && _rowEditors.TryGetValue(picked.Key, out var editor))
                JumpToRow(picked.Key, editor);
            else
                UpdateAddRow();
        };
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

        _chatScroll.Content = _chatLog;
        _chatScroll.Height = 150;
        _chatSend.Click += async (_, _) => await SendChat();
        _chatInput.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; await SendChat(); }
        };
        _apiKeyBox.Text = _agentSettings.ApiKey;
        _modelBox.Text = _agentSettings.Model;
        _saveKey.Click += (_, _) => SaveAgentKey();
        _openAiRow.Children.Add(WithDock(_saveKey, Dock.Right));
        _openAiRow.Children.Add(WithDock(_modelBox, Dock.Right));
        _modelBox.Margin = new Thickness(6, 0);
        _apiKeyBox.Margin = new Thickness(0, 0, 6, 0);
        _openAiRow.Children.Add(_apiKeyBox);

        _providerBox.ItemsSource = new[] { "Use Cursor", "Use OpenAI key" };
        _providerBox.SelectedIndex = _agentSettings.UseCursor ? 0 : 1;
        _providerBox.SelectionChanged += (_, _) => SetProvider(_providerBox.SelectedIndex == 0);
        _cursorModelBox.ItemsSource = new[] { _agentSettings.CursorModel };
        _cursorModelBox.SelectedItem = _agentSettings.CursorModel;
        _cursorModelBox.SelectionChanged += (_, _) =>
        {
            if (_cursorModelBox.SelectedItem is string model)
            {
                _agentSettings.CursorModel = model;
                _agentSettings.Save();
            }
        };
        _cursorRow.Children.Add(WithDock(_cursorModelBox, Dock.Right));
        _cursorRow.Children.Add(new TextBlock
        {
            Text = "Cursor model",
            FontSize = 12,
            Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center
        });
        var providerRow = new DockPanel { LastChildFill = true, Margin = new Thickness(12, 0, 12, 4) };
        providerRow.Children.Add(WithDock(_providerBox, Dock.Left));
        Opened += async (_, _) => await RefreshCursorAsync();
        ApplyProviderUi();

        var chatInputRow = new DockPanel { LastChildFill = true, Margin = new Thickness(12, 4, 12, 8) };
        chatInputRow.Children.Add(WithDock(_chatSend, Dock.Right));
        _chatInput.Margin = new Thickness(0, 0, 6, 0);
        chatInputRow.Children.Add(_chatInput);

        var chat = new StackPanel
        {
            Children =
            {
                new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#D1D1D6")) },
                _agentTitle,
                providerRow,
                _cursorRow,
                _openAiRow,
                new Border { Margin = new Thickness(12, 0, 12, 0), Child = _chatScroll },
                chatInputRow
            }
        };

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
        root.Children.Add(WithDock(chat, Dock.Bottom));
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
        _traceChain = chain;
        _traceSite = isReturnedWidget && chain is { Count: > 0 } && chain[^1].MethodSelector == selector ? chain[^1].Site : null;
        _chain = sharedCount > 1 ? chain : null;
        if (chain is { Count: > 0 })
        {
            var outer = chain[0];
            _flatten.Content = $"Flatten into {FirstKeyword(outer.Site.ParentSelector)}";
            ToolTip.SetTip(_flatten,
                $"Replace this call of {FirstKeyword(outer.MethodSelector)} in {FirstKeyword(outer.Site.ParentSelector)} with its widgets, " +
                "so they can be edited on their own. Other calls keep using the method.");
            _flatten.IsVisible = true;
        }
        else
        {
            _flatten.IsVisible = false;
        }
        // One step from a caller drawn once: an override at that call is enough, no copied method needed.
        _site = _chain is { Count: 1 } && isReturnedWidget ? _chain[0].Site : null;
        _copyOnly = copyOnly && _chain is not null;

        _scopeBar.IsVisible = sharedCount > 1;
        _scopeOne.IsEnabled = _chain is not null;
        ToolTip.SetTip(_scopeAll, "Change the value in the code that writes it. The note under each property says how many copies share it.");
        ToolTip.SetTip(_scopeOne, _chain is null
            ? $"{selector} draws these in a loop, so one cannot be changed alone."
            : _site is not null ? $"Saved as an override where {_site.ParentSelector} adds this one"
            : $"Adds a new argument to {string.Join(" → ", _chain.Select(c => c.MethodSelector))} so only this one changes. This changes those method signatures.");
        _settingScope = true;
        _scopeOne.IsChecked = _copyOnly;
        _scopeAll.IsChecked = !_copyOnly;
        _settingScope = false;
        UpdateScopeNote();

        SetStatus("", false);
        Reload();
        ResetChatIfNeeded();
    }

    private void UpdateScopeNote()
    {
        _shared.IsVisible = _sharedCount > 1;
        _shared.Text = _sharedCount <= 1 ? ""
            : CopyOnly && _site is not null ? $"Changes only this one (saved where {_site.ParentSelector} adds it). ● marks values set just here."
            : CopyOnly ? $"The first change adds an argument through {string.Join(" → ", _chain!.Select(c => c.MethodSelector))} so only this one changes."
            : $"{_sharedCount} copies on screen. Each value is changed where it is written; the note under it says how many copies that reaches.";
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
        _rowEditors.Clear();
        var read = Overriding
            ? LiveWidgetSource.TryReadCopy(_workspace, _className, _selector, _originIndex, _site!, out var sheet, out var error)
            : LiveWidgetSource.TryReadTraced(_workspace, _className, _selector, _originIndex, _traceChain, _traceSite, out sheet, out error);
        if (!read)
        {
            _sheet = null;
            _originalCaptured = false;
            _title.Text = "Not editable";
            _origin.Text = $"{_className} >> {_selector}";
            _options = [];
            _addKey.ItemsSource = null;
            UpdateAddRow();
            SetStatus(error ?? "This widget is not in a saved method.", true);
            return;
        }

        _sheet = sheet;
        if (!_originalCaptured)
        {
            _originalProperties = sheet.Properties.ToList();
            _originalCaptured = true;
        }
        _title.Text = sheet.Kind;
        _origin.Text = $"{sheet.ClassName} >> {sheet.Selector}   widget #{sheet.OriginIndex}";

        var styled = CopyOnly ? [] : StyledValues?.Invoke() ?? [];
        if (sheet.Properties.Count == 0 && styled.Count == 0)
            _rows.Children.Add(new TextBlock { Text = "No properties set. Add one below.", Foreground = Muted, FontSize = 12 });
        foreach (var p in sheet.Properties)
            _rows.Children.Add(p.IsFlag ? FlagRow(p) : ValueRow(p));
        if (styled.Count > 0)
        {
            _rows.Children.Add(new TextBlock
            {
                Text = "From styles",
                FontSize = 11,
                FontWeight = FontWeight.SemiBold,
                Foreground = Muted,
                Margin = new Thickness(0, 8, 0, 0)
            });
            foreach (var v in styled)
                _rows.Children.Add(StyledRow(v));
        }

        var known = LiveWidgetSource.OptionsFor(sheet.Kind).Select(o => o.Key).ToHashSet(StringComparer.Ordinal);
        _options = LiveWidgetSource.OptionsFor(sheet.Kind)
            .Concat(sheet.Properties
                .Where(p => !known.Contains(p.Key))
                .Select(p => new LiveWidgetOption(p.Key, p.IsFlag, "", "")))
            .OrderBy(o => o.Key, StringComparer.Ordinal)
            .ToList();
        _addKey.ItemsSource = _options
            .Select(o => (o.IsFlag ? o.Key : o.Key + ":") + (_rowEditors.ContainsKey(o.Key) ? "   (set)" : ""))
            .ToList();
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
        _rowEditors[p.Key] = box;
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
        // A value passed in by a caller is part of that call, so it is changed, not removed.
        remove.IsVisible = (!Overriding || p.IsOverride) && (p.Via is null || CopyOnly);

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

        if (CopyOnly || WhereNote(p) is not { } note)
            return row;
        return new StackPanel
        {
            Spacing = 1,
            Children =
            {
                row,
                new TextBlock
                {
                    Text = note,
                    FontSize = 10,
                    Foreground = Muted,
                    Margin = new Thickness(124, 0, 0, 2),
                    TextWrapping = TextWrapping.Wrap
                }
            }
        };
    }

    private void FlattenOutermostCall()
    {
        if (_traceChain is not { Count: > 0 } chain)
            return;
        var outer = chain[0];
        string? err;
        bool ok;
        try { ok = LiveWidgetSource.TryInlineCall(_workspace, outer, out err); }
        catch (Exception ex) { ok = false; err = ex.Message; }
        if (!ok)
        {
            SetStatus(err ?? "Could not flatten.", true);
            return;
        }
        Flattened?.Invoke($"Flattened {FirstKeyword(outer.MethodSelector)} into {FirstKeyword(outer.Site.ParentSelector)}. Click a widget to edit it on its own.");
        Close();
    }

    /// <summary>A value set by a <c>styles</c> rule. Editing changes the rule; adding the property on the widget overrides it.</summary>
    private Control StyledRow(LiveStyledValue v)
    {
        var label = new TextBlock
        {
            Text = v.Key,
            Width = 120,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontSize = 12,
            FontStyle = FontStyle.Italic
        };
        var box = new TextBox { Text = v.Value, FontSize = 12, MinHeight = 26, Padding = new Thickness(6, 3) };
        var committed = false;
        void Commit(string text)
        {
            if (_rebuilding || committed || text.Trim() == v.Value)
                return;
            committed = true;
            Apply(() => SetStyleValue(v, text), $"Changed {v.Key} in the style '{v.Rule}'");
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Commit(box.Text ?? ""); e.Handled = true; }
            else if (e.Key == Key.Escape) { box.Text = v.Value; e.Handled = true; }
        };
        box.LostFocus += (_, _) => Commit(box.Text ?? "");

        var row = new DockPanel { LastChildFill = true };
        row.Children.Add(WithDock(label, Dock.Left));
        if (LiveWidgetSource.IsColorKey(v.Key))
            row.Children.Add(WithDock(ColorSwatch(LiveWidgetSource.LiteralColorText(v.Value), hex => Commit(hex)), Dock.Right));
        row.Children.Add(box);
        return new StackPanel
        {
            Spacing = 1,
            Children =
            {
                row,
                new TextBlock
                {
                    Text = $"from style '{v.Rule}' · changes every widget it matches. Add {v.Key} below to override just this one.",
                    FontSize = 10,
                    Foreground = Muted,
                    Margin = new Thickness(124, 0, 0, 2),
                    TextWrapping = TextWrapping.Wrap
                }
            }
        };
    }

    private string? SetStyleValue(LiveStyledValue v, string value)
    {
        if (AppClassName is null)
            return "No app class for styles.";
        return LiveWidgetSource.TrySetStyleRule(_workspace, AppClassName, v.Rule, v.Key, value, out var err)
            ? null
            : err ?? "Could not save the style.";
    }

    /// <summary>"set in counterCard: as face: · changes 2 copies" — where a commit lands and how far it reaches.</summary>
    private string? WhereNote(LiveWidgetProperty p)
    {
        if (_className is null || _selector is null)
            return null;
        if (!p.IsLiteral && p.Via is null)
            return "computed in code; open the method to change how";
        var owner = p.WrittenIn ?? _selector;
        var copies = CopiesOf?.Invoke(_className, owner) ?? (p.WrittenIn is null ? _sharedCount : 1);
        var reach = copies > 1 ? $"changes {copies} copies" : "changes only this one";
        if (p.Via is not null)
            return $"set in {FirstKeyword(owner)} as {p.Via} · {reach}";
        if (p.IsOverride)
            return $"set where {FirstKeyword(owner)} adds it · {reach}";
        return copies > 1 ? $"in {FirstKeyword(owner)} · {reach}" : null;
    }

    private static string FirstKeyword(string selector)
    {
        var colon = selector.IndexOf(':');
        return colon < 0 ? selector : selector[..(colon + 1)];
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
        _rowEditors[flag] = check;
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
        string? err;
        if (Overriding)
            return LiveWidgetSource.TrySetCopy(_workspace, _site!, key, value, out err) ? null : err ?? "Could not save.";
        if (CopyOnly)
            return SpecializeValue(key, value);
        return LiveWidgetSource.TrySetTraced(_workspace, _className!, _selector!, _originIndex, _traceChain, _traceSite, key, value, out err)
            ? null
            : err ?? "Could not save.";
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

    /// <summary>Scroll to an already-set property and put the cursor in its value.</summary>
    private void JumpToRow(string key, Control editor)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _addKey.SelectedIndex = -1;
            UpdateAddRow();
            editor.BringIntoView();
            editor.Focus();
            if (editor is TextBox box)
                box.SelectAll();
            SetStatus($"{key} is already set. Edit it in its row.", false);
        });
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

    private void ResetChatIfNeeded()
    {
        var target = _className is null || _selector is null ? null : $"{_className}|{_selector}|{_originIndex}";
        if (target == _chatTarget)
            return;
        _chatTarget = target;
        _chatLog.Children.Clear();
        _chatInput.Text = "";
        _agentConversation.Clear();
        _cursorSessionId = null;
        _originalCaptured = false;
        _originalProperties = [];
        if (_sheet is { } current)
        {
            _originalProperties = current.Properties.ToList();
            _originalCaptured = true;
        }
        if (_sheet is { } sheet)
            AppendChat(sheet.Kind, AgentGreeting(sheet.Kind), mine: false);
        else
            AppendChat("Widget", "This widget is not editable from chat.", mine: false);
    }

    private string AgentGreeting(string kind)
        => _agentSettings.UseCursor
            ? _cursorReady
                ? $"Ask me to edit this {kind}. I use your Cursor account, so usage is billed to Cursor."
                : $"Sign in with Cursor (`agent login`), then ask me to edit this {kind}."
            : _agentSettings.HasKey
                ? $"Ask me to edit this {kind}. I use your OpenAI key, so the tokens are billed to you."
                : $"Paste your OpenAI API key above, then ask me to edit this {kind}. You pay for your own tokens.";

    private void SaveAgentKey()
    {
        _agentSettings.ApiKey = (_apiKeyBox.Text ?? "").Trim();
        _agentSettings.Model = string.IsNullOrWhiteSpace(_modelBox.Text) ? "gpt-6-luna" : _modelBox.Text.Trim();
        _agentSettings.Save();
        SetStatus(_agentSettings.HasKey ? "Saved your API key on this machine." : "API key cleared.", false);
    }

    private void SetProvider(bool useCursor)
    {
        _agentSettings.Provider = useCursor ? "cursor" : "openai";
        _agentSettings.Save();
        ApplyProviderUi();
        if (_sheet is { } sheet)
            AppendChat(sheet.Kind, AgentGreeting(sheet.Kind), mine: false);
    }

    private void ApplyProviderUi()
    {
        var cursor = _agentSettings.UseCursor;
        _cursorRow.IsVisible = cursor;
        _openAiRow.IsVisible = !cursor;
        _agentTitle.Text = cursor ? "Agent  ·  your Cursor account" : "Agent  ·  your OpenAI key";
    }

    private async Task RefreshCursorAsync()
    {
        try
        {
            _cursorReady = CursorCli.FindAgent() is not null && await CursorCli.IsLoggedInAsync();
            if (_cursorReady)
            {
                var models = await CursorCli.ListModelsAsync();
                _cursorModelBox.ItemsSource = models;
                _cursorModelBox.SelectedItem = models.Contains(_agentSettings.CursorModel) ? _agentSettings.CursorModel : models[0];
            }
        }
        catch
        {
            _cursorReady = false;
        }
        ApplyProviderUi();
    }

    private async Task SendChat()
    {
        var text = (_chatInput.Text ?? "").Trim();
        if (text.Length == 0 || _agentBusy)
            return;

        if (_agentSettings.UseCursor)
        {
            if (!_cursorReady)
                await RefreshCursorAsync();
            if (!_cursorReady)
            {
                AppendChat("Agent", "Cursor is not signed in on this machine. Run `agent login`, or switch to Use OpenAI key.", mine: false);
                return;
            }
        }
        else if (!_agentSettings.HasKey)
        {
            SaveAgentKey();
            if (!_agentSettings.HasKey)
            {
                AppendChat("Agent", "Paste your OpenAI API key and click Save key. Studio does not include a key.", mine: false);
                return;
            }
        }

        AppendChat("You", text, mine: true);
        _chatInput.Text = "";
        if (_sheet is null)
        {
            AppendChat("Widget", "This widget is not in a saved method, so chat cannot edit it.", mine: false);
            return;
        }

        _agentBusy = true;
        _chatSend.IsEnabled = false;
        try
        {
            var reply = _agentSettings.UseCursor
                ? await RunCursorAsync(text)
                : await new LiveWidgetSheetAgent(AgentHttp, _agentSettings.ApiKey, _agentSettings.Model, _agentSettings.BaseUrl)
                    .RunAsync(new SheetTools(this), _agentConversation, text);
            Reload();
            AppendChat(_sheet?.Kind ?? "Widget", reply, mine: false);
            SetStatus(reply, false);
        }
        catch (Exception ex)
        {
            AppendChat("Agent", ex.Message, mine: false);
            SetStatus(ex.Message, true);
        }
        finally
        {
            _agentBusy = false;
            _chatSend.IsEnabled = true;
        }
    }

    private async Task<string> RunCursorAsync(string text)
    {
        var tools = new SheetTools(this);
        var prompt =
            "You edit only the widget selected in the TalkDSL property sheet. " +
            "Do not edit files. Reply with JSON only, no markdown: " +
            "{\"reply\":\"short sentence\",\"edits\":[{\"op\":\"set|remove|restore|restore_all|flag\",\"key\":\"padding\",\"value\":\"20\"}]}. " +
            "Use restore when the user wants the original value. " +
            "Color values must be a hex color, a color name, or the existing expression such as an AppThemeBinding. " +
            "Never put a thickness into a color property.\n\n" +
            tools.Describe() + "\n\nUser: " + text;
        var model = _cursorModelBox.SelectedItem as string ?? _agentSettings.CursorModel;
        var (result, sessionId) = await CursorCli.AskAsync(
            prompt, model, _workspace.ProjectRoot, _cursorSessionId);
        _cursorSessionId = sessionId;
        return ApplyAgentPlan(LiveWidgetAgentPlan.Parse(result));
    }

    private string ApplyAgentPlan(LiveWidgetAgentPlanResult plan)
    {
        foreach (var edit in plan.Edits)
        {
            var error = edit.Op switch
            {
                "set" => ApplyAgentSet(edit.Key ?? "", edit.Value ?? ""),
                "flag" => ApplyAgentSet(edit.Key ?? "", edit.Value ?? "true"),
                "remove" => ApplyAgentSet(edit.Key ?? "", ""),
                "restore" => RestoreAgentProperty(edit.Key ?? ""),
                "restore_all" => RestoreAgentAll(),
                _ => null
            };
            if (error is not null && LooksLikeError(error))
                return error;
        }
        Reload();
        return plan.Reply;
    }

    private static bool LooksLikeError(string text)
        => text.Contains("needs a", StringComparison.OrdinalIgnoreCase)
           || text.Contains("no property", StringComparison.OrdinalIgnoreCase)
           || text.Contains("Could not", StringComparison.OrdinalIgnoreCase)
           || text.Contains("No widget", StringComparison.OrdinalIgnoreCase);

    private void AppendChat(string who, string text, bool mine)
    {
        _chatLog.Children.Add(new TextBlock
        {
            Text = $"{who}: {text}",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            FontWeight = mine ? FontWeight.SemiBold : FontWeight.Normal,
            Foreground = mine ? Brushes.White : Muted
        });
        Dispatcher.UIThread.Post(() => _chatScroll.ScrollToEnd());
    }

    private sealed class SheetTools(LivePropertySheetWindow sheet) : ILiveWidgetSheetTools
    {
        public string Describe()
        {
            if (sheet._sheet is not { } current)
                return "No widget is selected.";
            return $"Selected {current.Kind} in {current.ClassName} >> {current.Selector} widget #{current.OriginIndex}.\n"
                   + sheet.ListProperties();
        }

        public string ListProperties() => sheet.ListProperties();

        public string SetProperty(string key, string value) => sheet.ApplyAgentSet(key, value);

        public string RemoveProperty(string key) => sheet.ApplyAgentSet(key, "");

        public string RestoreProperty(string key) => sheet.RestoreAgentProperty(key);

        public string RestoreAll() => sheet.RestoreAgentAll();
    }

    private string ListProperties()
    {
        if (_sheet is null)
            return "No widget is selected.";
        var now = _sheet.Properties.Count == 0
            ? "(none)"
            : string.Join(", ", _sheet.Properties.Select(p => p.IsFlag ? p.Key : $"{p.Key}={p.Value}"));
        var original = _originalProperties.Count == 0
            ? "(none)"
            : string.Join(", ", _originalProperties.Select(p => p.IsFlag ? p.Key : $"{p.Key}={p.Value}"));
        var allowed = string.Join(", ", LiveWidgetSource.OptionsFor(_sheet.Kind).Select(o => o.IsFlag ? o.Key : o.Key + ":"));
        return $"Now: {now}. Original: {original}. Allowed: {allowed}.";
    }

    private string ApplyAgentSet(string key, string value)
    {
        key = (key ?? "").Trim().TrimEnd(':');
        if (_sheet is null)
            return "No widget is selected.";
        var allowed = LiveWidgetSource.OptionsFor(_sheet.Kind).Select(o => o.Key)
            .Concat(_sheet.Properties.Select(p => p.Key))
            .ToHashSet(StringComparer.Ordinal);
        if (!allowed.Contains(key))
            return $"This {_sheet.Kind} has no property named '{key}'.";
        if (LiveWidgetEditGuard.Check(key, value) is { } bad)
            return bad;
        var option = LiveWidgetSource.OptionsFor(_sheet.Kind).FirstOrDefault(o => o.Key == key);
        string? error;
        if (option is { IsFlag: true } || _sheet.Properties.Any(p => p.Key == key && p.IsFlag))
            error = SetFlag(key, value.Trim() is not ("" or "false" or "off" or "0"));
        else
            error = SetValue(key, value);
        if (error is not null)
            return error;
        Reload();
        return value.Trim().Length == 0 ? $"Removed {key}." : $"Set {key} to {value}.";
    }

    private string RestoreAgentProperty(string key)
    {
        key = (key ?? "").Trim().TrimEnd(':');
        var original = _originalProperties.FirstOrDefault(p => p.Key.Equals(key, StringComparison.Ordinal));
        if (original is null)
            return ApplyAgentSet(key, "");
        return original.IsFlag ? ApplyAgentSet(key, "true") : ApplyAgentSet(key, original.Value);
    }

    private string RestoreAgentAll()
    {
        if (_sheet is null)
            return "No widget is selected.";
        var current = _sheet.Properties.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var original = _originalProperties.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var key in current.Except(original))
            ApplyAgentSet(key, "");
        foreach (var p in _originalProperties)
            RestoreAgentProperty(p.Key);
        Reload();
        return "Restored the original properties.";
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
