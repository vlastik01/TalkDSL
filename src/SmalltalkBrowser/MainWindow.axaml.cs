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
            _mvuQueue.Writer.TryComplete();
            _lifetimeCts.Cancel();
        };

        _ = Task.Run(() => ProcessMvuQueueAsync(_lifetimeCts.Token));

        EnqueueMvuWork(() =>
        {
            _model = _workspace.Interpreter.SendMessage(_instance, "init");
            _workspace.Interpreter.Debugger.ResetStepState();
            RenderCurrentModel();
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

    private void RenderCurrentModel()
    {
        var dispatchBlock = new NativeDispatchBlock(_workspace.Interpreter, msg =>
        {
            _model = _workspace.Interpreter.SendMessage(_instance, "update:model:", msg, _model);
            _workspace.Interpreter.Debugger.ResetStepState();
            RenderCurrentModel();
        });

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
        switch (node.Kind)
        {
            case "VerticalStack":
            {
                var sp = new StackPanel { Orientation = Orientation.Vertical, Spacing = Convert.ToDouble(node.Props.GetValueOrDefault("spacing", 8)) };
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                return sp;
            }
            case "HorizontalStack":
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Convert.ToDouble(node.Props.GetValueOrDefault("spacing", 8)) };
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                return sp;
            }
            case "Label":
                return new TextBlock
                {
                    Text = node.Props.GetValueOrDefault("text")?.ToString() ?? "",
                    FontSize = Convert.ToDouble(node.Props.GetValueOrDefault("fontSize", 16)),
                    FontWeight = node.Props.ContainsKey("bold") ? FontWeight.Bold : FontWeight.Normal
                };
            case "Button":
            {
                var btn = new Button { Content = node.Props.GetValueOrDefault("text")?.ToString() ?? "Button" };
                if (node.Props.GetValueOrDefault("onTap") is StBlock tapBlock)
                    btn.Click += (_, _) => EnqueueMvuWork(() => tapBlock.Value());
                return btn;
            }
            case "ListView":
            {
                var sp = new StackPanel { Spacing = 6 };
                if (node.Props.GetValueOrDefault("items") is IEnumerable<object?> items)
                {
                    foreach (var it in items)
                        sp.Children.Add(new Border { Padding = new Avalonia.Thickness(8), CornerRadius = new Avalonia.CornerRadius(6), Child = new TextBlock { Text = it?.ToString() ?? "" } });
                }
                return sp;
            }
            default:
                return new TextBlock { Text = $"[{node.Kind}]" };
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
