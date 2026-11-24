using System.Collections.Concurrent;
using System.Threading.Channels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SmalltalkBrowser.ViewModels;
using St2Native.Core.Interpreter;

namespace SmalltalkBrowser;

public partial class MainWindow : Window
{
    private readonly CancellationTokenSource _lifetimeCts = new();
    private readonly List<LiveDesktopAppWindow> _liveWindows = new();
    private volatile bool _isClosed;

    public MainWindow()
    {
        InitializeComponent();

        Closed += (_, _) =>
        {
            _isClosed = true;
            _lifetimeCts.Cancel();
            if (DataContext is SystemBrowserViewModel vm)
                vm.Workspace.Interpreter.Debugger.RequestShutdown();
            foreach (var win in _liveWindows.ToList())
                win.Close();
            _liveWindows.Clear();
        };

        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);

        DataContextChanged += (_, _) =>
        {
            if (DataContext is not SystemBrowserViewModel vm) return;

            SmalltalkEditor.Text = vm.EditorText;
            WorkspaceEditor.Text = vm.WorkspacePlaygroundText;
            SwiftEditor.Text = vm.SwiftPreview;
            KotlinEditor.Text = vm.KotlinPreview;
            CSharpDesktopEditor.Text = vm.CsharpDesktopPreview;
            CSharpEditor.Text = vm.CsharpPreview;

            SmalltalkEditor.TextChanged += (_, _) => vm.EditorText = SmalltalkEditor.Text;

            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(vm.EditorText) && SmalltalkEditor.Text != vm.EditorText)
                    SmalltalkEditor.Text = vm.EditorText;
                else if (e.PropertyName == nameof(vm.SwiftPreview))
                    SwiftEditor.Text = vm.SwiftPreview;
                else if (e.PropertyName == nameof(vm.KotlinPreview))
                    KotlinEditor.Text = vm.KotlinPreview;
                else if (e.PropertyName == nameof(vm.CsharpDesktopPreview))
                    CSharpDesktopEditor.Text = vm.CsharpDesktopPreview;
                else if (e.PropertyName == nameof(vm.CsharpPreview))
                    CSharpEditor.Text = vm.CsharpPreview;
                else if (e.PropertyName == nameof(vm.IsAddingProtocol) && vm.IsAddingProtocol)
                    Dispatcher.UIThread.Post(() => NewProtocolTextBox.Focus());
                else if (e.PropertyName == nameof(vm.IsCreatingNewItem) && vm.IsCreatingNewItem)
                    Dispatcher.UIThread.Post(() => SmalltalkEditor.Focus());
            };

            NewProtocolTextBox.KeyDown += (_, ke) =>
            {
                if (ke.Key == Key.Enter)
                {
                    vm.ConfirmNewProtocol();
                    ke.Handled = true;
                }
                else if (ke.Key == Key.Escape)
                {
                    vm.CancelNewProtocol();
                    ke.Handled = true;
                }
            };

            vm.DebuggerActivated += () =>
            {
                if (!_isClosed)
                    Activate();
            };

            RunDesktopAppButton.Click += (_, _) => LaunchLiveApp(vm);
            DebugItButton.Click += (_, _) => RunWorkspaceSnippet(vm, stepInto: true);
            ClassesListBox.Tapped += (_, _) =>
            {
                if (vm.SelectedClass is not null && vm.SelectedMethod is not null)
                    vm.ShowClassDefinition();
            };
        };
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs ke)
    {
        if (DataContext is not SystemBrowserViewModel vm) return;

        bool mod = ke.KeyModifiers.HasFlag(KeyModifiers.Control) || ke.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (mod && ke.Key == Key.S)
        {
            vm.SaveMethod();
            ke.Handled = true;
        }
        else if (mod && ke.Key == Key.P)
        {
            RunWorkspaceSnippet(vm, stepInto: false);
            ke.Handled = true;
        }
        else if (mod && ke.Key == Key.D)
        {
            RunWorkspaceSnippet(vm, stepInto: true);
            ke.Handled = true;
        }
        else if (vm.IsDebuggerPaused)
        {
            if (ke.Key == Key.F5) { vm.ContinueDebug(); ke.Handled = true; }
            else if (ke.Key == Key.F10) { vm.StepOverDebug(); ke.Handled = true; }
            else if (ke.Key == Key.F11 && ke.KeyModifiers.HasFlag(KeyModifiers.Shift)) { vm.StepOutDebug(); ke.Handled = true; }
            else if (ke.Key == Key.F11) { vm.StepIntoDebug(); ke.Handled = true; }
        }
    }

    private void RunWorkspaceSnippet(SystemBrowserViewModel vm, bool stepInto)
    {
        if (_isClosed) return;

        if (vm.Workspace.Interpreter.Debugger.IsPaused)
        {
            vm.StatusMessage = "Debugger is currently paused. Continue or Abort before starting another run.";
            vm.SelectedTabIndex = SystemBrowserViewModel.DebuggerTabIndex;
            return;
        }

        var selected = WorkspaceEditor.SelectedText;
        bool hasSelection = !string.IsNullOrWhiteSpace(selected);
        var code = hasSelection ? selected : WorkspaceEditor.Text;
        if (string.IsNullOrWhiteSpace(code))
        {
            vm.StatusMessage = "Workspace is empty.";
            return;
        }

        int insertOffset = hasSelection
            ? WorkspaceEditor.SelectionStart + WorkspaceEditor.SelectionLength
            : WorkspaceEditor.Text.Length;

        var dbg = vm.Workspace.Interpreter.Debugger;
        dbg.ResetStepState();
        if (stepInto)
        {
            dbg.ArmStepInto();
            vm.SelectedTabIndex = SystemBrowserViewModel.DebuggerTabIndex;
        }

        vm.StatusMessage = stepInto ? "Debugging Workspace snippet..." : "Evaluating Workspace snippet...";
        var token = _lifetimeCts.Token;

        _ = Task.Run(() =>
        {
            using (dbg.BindCancellation(token))
            {
                try
                {
                    var res = vm.Workspace.Interpreter.Evaluate(code);
                    var formatted = SmalltalkInterpreter.FormatValue(res);
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (_isClosed) return;
                        if (hasSelection && insertOffset <= WorkspaceEditor.Document.TextLength)
                            WorkspaceEditor.Document.Insert(insertOffset, $" \"=> {formatted}\"");
                        vm.DebuggerStatusText = $"Finished => {formatted}";
                        vm.StatusMessage = $"Evaluated => {formatted}";
                    });
                }
                catch (DebugAbortedException)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (_isClosed) return;
                        vm.DebuggerStatusText = "Aborted — idle.";
                        vm.StatusMessage = "Debug session aborted.";
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (_isClosed) return;
                        vm.DebuggerStatusText = $"Error: {ex.Message}";
                        vm.StatusMessage = $"Evaluation error: {ex.Message}";
                    });
                }
                finally
                {
                    dbg.ResetStepState();
                }
            }
        }, token);
    }

    private void LaunchLiveApp(SystemBrowserViewModel vm)
    {
        var projectEntryName = vm.Workspace.LastResolvedSpec?.Definition.EntryClass;

        var appCls = IsMvuAppClass(vm, vm.SelectedClass)
            ? vm.SelectedClass
            : (!string.IsNullOrWhiteSpace(projectEntryName)
                ? vm.Workspace.Classes.FirstOrDefault(c => c.Name == projectEntryName && IsMvuAppClass(vm, c))
                : null)
              ?? vm.Workspace.Classes.FirstOrDefault(c => IsMvuAppClass(vm, c));

        if (appCls is null)
        {
            var requested = vm.SelectedClass?.Name ?? projectEntryName ?? "CounterApp";
            vm.StatusMessage = $"No SmalltalkMVUApp subclass found for '{requested}'.";
            return;
        }

        vm.StatusMessage = $"Launched live desktop app: {appCls.Name}";
        var win = new LiveDesktopAppWindow(vm.Workspace, appCls, () => vm.NotifyExecutionIdle());
        _liveWindows.Add(win);
        win.Closed += (_, _) => _liveWindows.Remove(win);
        win.Show();
    }

    private static bool IsMvuAppClass(SystemBrowserViewModel vm, St2Native.Core.Ast.ClassNode? cls)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = cls;
        while (current is not null && visited.Add(current.Name))
        {
            if (current.SuperclassName == "SmalltalkMVUApp")
                return true;
            if (string.IsNullOrEmpty(current.SuperclassName))
                return false;
            current = vm.Workspace.Classes.FirstOrDefault(c => c.Name == current.SuperclassName);
        }
        return false;
    }
}

public class LiveDesktopAppWindow : Window
{
    private readonly St2Native.Core.Workspace.SmalltalkWorkspace _workspace;
    private readonly St2Native.Core.Ast.ClassNode _appClass;
    private readonly Action? _onCycleFinished;
    private readonly StInstance _instance;
    private volatile object? _model;
    private readonly Border _host = new() { Padding = new Avalonia.Thickness(16) };
    private readonly TextBlock _stateBar = new() { FontSize = 12, Foreground = Brushes.LightGray };

    private readonly CancellationTokenSource _lifetimeCts = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _activeCmds = new(StringComparer.Ordinal);
    private readonly Channel<Action> _mvuQueue = Channel.CreateUnbounded<Action>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private volatile bool _isClosed;
    private int _pendingCount;

    public LiveDesktopAppWindow(
        St2Native.Core.Workspace.SmalltalkWorkspace workspace,
        St2Native.Core.Ast.ClassNode appClass,
        Action? onCycleFinished = null)
    {
        _workspace = workspace;
        _appClass = appClass;
        _onCycleFinished = onCycleFinished;
        Title = $"Live SmallSharp App — {appClass.Name}";
        Width = 520;
        Height = 420;

        _instance = _workspace.Interpreter.Instantiate(appClass.Name);

        var dock = new DockPanel();
        var footer = new Border { Background = Brushes.Black, Padding = new Avalonia.Thickness(10, 6), Child = _stateBar };
        DockPanel.SetDock(footer, Dock.Bottom);
        dock.Children.Add(footer);
        dock.Children.Add(_host);
        Content = dock;

        void OnDebuggerPaused(DebugPauseSnapshot snapshot)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed) return;
                _stateBar.Text = $"⏸ PAUSED at {snapshot.LocationDisplay} — use Debugger tab in System Browser";
            });
        }

        _workspace.Interpreter.Debugger.Paused += OnDebuggerPaused;

        Closed += (_, _) =>
        {
            _isClosed = true;
            _workspace.Interpreter.Debugger.Paused -= OnDebuggerPaused;
            CancelAllCommands();
            _mvuQueue.Writer.TryComplete();
            _lifetimeCts.Cancel();
        };

        _ = Task.Run(() => ProcessMvuQueueAsync(_lifetimeCts.Token));

        EnqueueMvuWork(() =>
        {
            var (initialModel, initialCmd) = StTransition.Unwrap(_workspace.Interpreter.SendMessage(_instance, "init"));
            _model = initialModel;
            _workspace.Interpreter.Debugger.ResetStepState();
            RenderCurrentModel();
            ExecuteCommand(initialCmd);
        });
    }

    private void EnqueueMvuWork(Action work)
    {
        if (_isClosed) return;

        int pending = Interlocked.Increment(ref _pendingCount);
        if (!_mvuQueue.Writer.TryWrite(work))
        {
            Interlocked.Decrement(ref _pendingCount);
            return;
        }

        if (pending > 1)
        {
            var queued = pending - 1;
            var modelSnapshot = SmalltalkInterpreter.FormatValue(_model);
            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed) return;
                _stateBar.Text = $"State: {modelSnapshot} ({queued} action{(queued == 1 ? "" : "s")} queued...)";
            });
        }
    }

    private async Task ProcessMvuQueueAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var work in _mvuQueue.Reader.ReadAllAsync(ct))
            {
                using (_workspace.Interpreter.Debugger.BindCancellation(ct))
                {
                    try
                    {
                        work();
                    }
                    catch (DebugAbortedException)
                    {
                        if (ct.IsCancellationRequested || _isClosed)
                            break;

                        var stateText = "State: " + SmalltalkInterpreter.FormatValue(_model) + " (debug aborted)";
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (_isClosed) return;
                            _stateBar.Text = stateText;
                        });
                    }
                    catch (Exception ex)
                    {
                        if (ct.IsCancellationRequested || _isClosed)
                            break;

                        Dispatcher.UIThread.Post(() =>
                        {
                            if (_isClosed) return;
                            _stateBar.Text = $"Runtime error: {ex.Message}";
                        });
                    }
                    finally
                    {
                        _workspace.Interpreter.Debugger.ResetStepState();
                        Interlocked.Decrement(ref _pendingCount);
                        _onCycleFinished?.Invoke();
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _lifetimeCts.Dispose();
        }
    }

    private void DispatchMessage(object? msg)
    {
        if (_isClosed) return;
        var (nextModel, nextCmd) = StTransition.Unwrap(
            _workspace.Interpreter.SendMessage(_instance, "update:model:", msg, _model));
        _model = nextModel;
        _workspace.Interpreter.Debugger.ResetStepState();
        RenderCurrentModel();
        ExecuteCommand(nextCmd);
    }

    private void CancelAllCommands()
    {
        foreach (var kv in _activeCmds.ToArray())
        {
            if (_activeCmds.TryRemove(kv.Key, out var cts))
            {
                try { cts.Cancel(); } catch (ObjectDisposedException) { }
                try { cts.Dispose(); } catch (ObjectDisposedException) { }
            }
        }
    }

    private CancellationTokenSource RegisterCommandCts(string? key, out string trackingKey)
    {
        trackingKey = string.IsNullOrEmpty(key) ? $"__anon_{Guid.NewGuid():N}" : key;
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);

        if (!string.IsNullOrEmpty(key))
        {
            if (_activeCmds.TryGetValue(key, out var previous))
            {
                try { previous.Cancel(); } catch (ObjectDisposedException) { }
            }
        }

        _activeCmds[trackingKey] = cts;
        return cts;
    }

    private void ReleaseCommandCts(string trackingKey, CancellationTokenSource cts)
    {
        if (_activeCmds.TryGetValue(trackingKey, out var current) && ReferenceEquals(current, cts))
            _activeCmds.TryRemove(trackingKey, out _);
        try { cts.Dispose(); } catch (ObjectDisposedException) { }
    }

    private void ExecuteCommand(StCmd cmd)
    {
        if (_isClosed || cmd.Kind == StCmdKind.None) return;

        switch (cmd.Kind)
        {
            case StCmdKind.OfMsg:
                EnqueueMvuWork(() => DispatchMessage(cmd.Message));
                break;

            case StCmdKind.Batch:
                foreach (var child in cmd.Commands)
                    ExecuteCommand(child);
                break;

            case StCmdKind.Cancel:
                if (!string.IsNullOrEmpty(cmd.Key) && _activeCmds.TryRemove(cmd.Key, out var existing))
                {
                    try { existing.Cancel(); } catch (ObjectDisposedException) { }
                }
                break;

            case StCmdKind.Delay:
            {
                var cts = RegisterCommandCts(cmd.Key, out var trackingKey);
                var ct = cts.Token;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(cmd.DelayMs, ct).ConfigureAwait(false);
                        if (!ct.IsCancellationRequested && !_isClosed)
                            EnqueueMvuWork(() => DispatchMessage(cmd.Message));
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    finally
                    {
                        ReleaseCommandCts(trackingKey, cts);
                    }
                }, ct);
                break;
            }

            case StCmdKind.RunTask when cmd.Task is not null:
            {
                var task = cmd.Task;
                var cts = RegisterCommandCts(cmd.Key, out var trackingKey);
                var ct = cts.Token;
                var cancelReg = ct.Register(() => task.Cancel());
                var ctxLabel = string.IsNullOrEmpty(cmd.Key) ? "Cmd" : $"Cmd #{cmd.Key}";

                _ = Task.Run(async () =>
                {
                    try
                    {
                        var val = await task.InnerTask.WaitAsync(ct).ConfigureAwait(false);
                        if (ct.IsCancellationRequested || _isClosed) return;

                        if (cmd.OnSuccess is not null)
                        {
                            object? nextMsg;
                            using (_workspace.Interpreter.Debugger.BeginAsyncContext($"{ctxLabel} onSuccess", task.OriginSummary))
                            using (_workspace.Interpreter.Debugger.BindCancellation(ct))
                            {
                                nextMsg = cmd.OnSuccess.Value(val);
                            }

                            if (!ct.IsCancellationRequested && !_isClosed && nextMsg is not null)
                                EnqueueMvuWork(() => DispatchMessage(nextMsg));
                        }
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (DebugAbortedException)
                    {
                    }
                    catch (Exception ex)
                    {
                        if (ct.IsCancellationRequested || _isClosed) return;
                        if (cmd.OnError is not null)
                        {
                            object? errMsg;
                            using (_workspace.Interpreter.Debugger.BeginAsyncContext($"{ctxLabel} onError", task.OriginSummary))
                            using (_workspace.Interpreter.Debugger.BindCancellation(ct))
                            {
                                errMsg = cmd.OnError.Value(StTask.UnwrapError(ex));
                            }

                            if (!ct.IsCancellationRequested && !_isClosed && errMsg is not null)
                                EnqueueMvuWork(() => DispatchMessage(errMsg));
                        }
                    }
                    finally
                    {
                        cancelReg.Dispose();
                        ReleaseCommandCts(trackingKey, cts);
                    }
                });
                break;
            }
        }
    }

    private void RenderCurrentModel()
    {
        var dispatchBlock = new NativeDispatchBlock(_workspace.Interpreter, DispatchMessage);

        var rootWidget = _workspace.Interpreter.SendMessage(_instance, "view:dispatch:", _model, dispatchBlock);
        var stateText = "State: " + SmalltalkInterpreter.FormatValue(_model);

        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosed) return;
            if (rootWidget is StWidgetNode w)
                _host.Child = BuildControl(w);
            _stateBar.Text = stateText;
        });
    }

    private Control BuildControl(StWidgetNode node)
    {
        Control control;
        bool handlesOwnBoxStyles = false;

        switch (node.Kind)
        {
            case "VerticalStack":
            {
                var sp = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Spacing = GetDoubleProp(node, "spacing", 8)
                };
                ApplyStackAlignment(sp, node, isVertical: true);
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                control = sp;
                break;
            }
            case "HorizontalStack":
            {
                var sp = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = GetDoubleProp(node, "spacing", 8)
                };
                ApplyStackAlignment(sp, node, isVertical: false);
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                control = sp;
                break;
            }
            case "ResponsiveStack":
            {
                var sp = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = GetDoubleProp(node, "spacing", 8)
                };
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                control = sp;
                break;
            }
            case "Card":
            {
                var sp = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Spacing = GetDoubleProp(node, "spacing", 8)
                };
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                var card = new Border
                {
                    Background = ParseBrush(GetProp(node, "backgroundColor")) ?? new SolidColorBrush(Color.Parse("#1E1E2E")),
                    Padding = new Avalonia.Thickness(GetDoubleProp(node, "padding", 16)),
                    CornerRadius = new Avalonia.CornerRadius(GetDoubleProp(node, "cornerRadius", 10)),
                    BorderBrush = new SolidColorBrush(Color.Parse("#45475A")),
                    BorderThickness = new Avalonia.Thickness(1),
                    Child = sp
                };
                control = card;
                handlesOwnBoxStyles = true;
                break;
            }
            case "ScrollView":
            {
                var orient = GetProp(node, "orientation")?.ToString()?.TrimStart('#');
                var isHoriz = string.Equals(orient, "horizontal", StringComparison.OrdinalIgnoreCase);
                var sp = new StackPanel
                {
                    Orientation = isHoriz ? Orientation.Horizontal : Orientation.Vertical,
                    Spacing = GetDoubleProp(node, "spacing", 8)
                };
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                control = new ScrollViewer
                {
                    HorizontalScrollBarVisibility = isHoriz ? Avalonia.Controls.Primitives.ScrollBarVisibility.Auto : Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = isHoriz ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                    Content = sp
                };
                break;
            }
            case "Label":
            {
                var tb = new TextBlock
                {
                    Text = GetProp(node, "text")?.ToString() ?? "",
                    FontSize = GetDoubleProp(node, "fontSize", 16),
                    FontWeight = HasFlag(node, "bold") ? FontWeight.Bold : FontWeight.Normal,
                    FontStyle = HasFlag(node, "italic") ? FontStyle.Italic : FontStyle.Normal
                };
                var fg = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"));
                if (fg is not null) tb.Foreground = fg;
                control = tb;
                break;
            }
            case "Button":
            {
                var btn = new Button { Content = GetProp(node, "text")?.ToString() ?? "Button" };
                var bg = ParseBrush(GetProp(node, "backgroundColor"));
                if (bg is not null) btn.Background = bg;
                var fg = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"));
                if (fg is not null) btn.Foreground = fg;
                if (TryGetDoubleProp(node, "padding", out var pad))
                    btn.Padding = new Avalonia.Thickness(pad);
                if (TryGetDoubleProp(node, "cornerRadius", out var cr))
                    btn.CornerRadius = new Avalonia.CornerRadius(cr);
                if ((GetProp(node, "onTap") ?? node.OnTap) is StBlock tapBlock)
                    btn.Click += (_, _) => EnqueueMvuWork(() => tapBlock.Value());
                control = btn;
                handlesOwnBoxStyles = true;
                break;
            }
            case "TextField":
            {
                var tb = new TextBox
                {
                    Text = GetProp(node, "text")?.ToString() ?? "",
                    Watermark = GetProp(node, "placeholder")?.ToString() ?? ""
                };
                var bg = ParseBrush(GetProp(node, "backgroundColor"));
                if (bg is not null) tb.Background = bg;
                var fg = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"));
                if (fg is not null) tb.Foreground = fg;
                if (GetProp(node, "onChange") is StBlock changeBlock)
                    tb.TextChanged += (_, _) => EnqueueMvuWork(() => changeBlock.Value(tb.Text ?? ""));
                control = tb;
                handlesOwnBoxStyles = true;
                break;
            }
            case "ListView":
            {
                var sp = new StackPanel { Spacing = GetDoubleProp(node, "spacing", 6) };
                if (GetProp(node, "items") is IEnumerable<object?> items)
                {
                    foreach (var it in items)
                        sp.Children.Add(new Border
                        {
                            Padding = new Avalonia.Thickness(8),
                            CornerRadius = new Avalonia.CornerRadius(6),
                            Child = new TextBlock { Text = it?.ToString() ?? "" }
                        });
                }
                control = sp;
                break;
            }
            case "Spacer":
            {
                var minLen = GetDoubleProp(node, "minLength", 12);
                control = new Border { MinWidth = minLen, MinHeight = minLen };
                break;
            }
            default:
                control = new TextBlock { Text = $"[{node.Kind}]" };
                break;
        }

        Control result = control;
        if (!handlesOwnBoxStyles)
        {
            var bg = ParseBrush(GetProp(node, "backgroundColor"));
            var hasPadding = TryGetDoubleProp(node, "padding", out var padding);
            var hasCornerRadius = TryGetDoubleProp(node, "cornerRadius", out var cornerRadius);

            if (bg is not null || hasPadding || hasCornerRadius)
            {
                var wrapper = new Border { Child = control };
                if (bg is not null) wrapper.Background = bg;
                if (hasPadding) wrapper.Padding = new Avalonia.Thickness(padding);
                if (hasCornerRadius) wrapper.CornerRadius = new Avalonia.CornerRadius(cornerRadius);
                result = wrapper;
            }
        }

        if (TryGetDoubleProp(node, "width", out var width)) result.Width = width;
        if (TryGetDoubleProp(node, "height", out var height)) result.Height = height;
        if (TryGetDoubleProp(node, "opacity", out var opacity)) result.Opacity = Math.Clamp(opacity, 0.0, 1.0);

        return result;
    }

    private static object? GetProp(StWidgetNode node, string key)
    {
        if (node.Props.TryGetValue(key, out var exact))
            return exact;
        foreach (var kv in node.Props)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        }
        return null;
    }

    private static bool HasFlag(StWidgetNode node, string key)
    {
        var val = GetProp(node, key);
        return val is true || (val is not null && !Equals(val, false));
    }

    private static double GetDoubleProp(StWidgetNode node, string key, double fallback)
        => TryGetDoubleProp(node, key, out var value) ? value : fallback;

    private static bool TryGetDoubleProp(StWidgetNode node, string key, out double value)
    {
        var raw = GetProp(node, key);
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

    private static IBrush? ParseBrush(object? value)
    {
        if (value is null) return null;
        var raw = value is StSymbol sym ? sym.Name : value.ToString();
        if (string.IsNullOrWhiteSpace(raw)) return null;
        raw = raw.Trim();
        if (Color.TryParse(raw, out var color))
            return new SolidColorBrush(color);
        if (!raw.StartsWith('#') && Color.TryParse("#" + raw, out color))
            return new SolidColorBrush(color);
        return null;
    }

    private static void ApplyStackAlignment(StackPanel sp, StWidgetNode node, bool isVertical)
    {
        var raw = GetProp(node, "alignment") is StSymbol sym
            ? sym.Name
            : GetProp(node, "alignment")?.ToString()?.TrimStart('#');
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

    private sealed class NativeDispatchBlock : StBlock
    {
        private readonly Action<object?> _onDispatch;
        public NativeDispatchBlock(SmalltalkInterpreter interp, Action<object?> onDispatch)
            : base(new List<string> { "msg" }, "", new Dictionary<string, object?>(), interp)
            => _onDispatch = onDispatch;

        public override object? Value(params object?[] args)
        {
            _onDispatch(args.ElementAtOrDefault(0));
            return null;
        }
    }
}
