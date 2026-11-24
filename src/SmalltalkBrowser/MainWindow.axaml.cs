using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SmalltalkBrowser.ViewModels;
using St2Native.Core.Interpreter;

namespace SmalltalkBrowser;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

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
            };

            KeyDown += (_, ke) =>
            {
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
            };

            RunDesktopAppButton.Click += (_, _) => LaunchLiveApp(vm);
            DebugItButton.Click += (_, _) => RunWorkspaceSnippet(vm, stepInto: true);

            Closed += (_, _) =>
            {
                if (vm.Workspace.Interpreter.Debugger.IsPaused)
                    vm.Workspace.Interpreter.Debugger.Resume(DebugStepAction.Abort);
            };
        };
    }

    private void RunWorkspaceSnippet(SystemBrowserViewModel vm, bool stepInto)
    {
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

        _ = Task.Run(() =>
        {
            try
            {
                var res = vm.Workspace.Interpreter.Evaluate(code);
                var formatted = SmalltalkInterpreter.FormatValue(res);
                Dispatcher.UIThread.Post(() =>
                {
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
                    vm.DebuggerStatusText = "Aborted — idle.";
                    vm.StatusMessage = "Debug session aborted.";
                });
            }
            catch (Exception ex)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    vm.DebuggerStatusText = $"Error: {ex.Message}";
                    vm.StatusMessage = $"Evaluation error: {ex.Message}";
                });
            }
            finally
            {
                dbg.ResetStepState();
            }
        });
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
        var win = new LiveDesktopAppWindow(vm.Workspace, appCls);
        win.Show(this);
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
    private readonly StInstance _instance;
    private object? _model;
    private readonly Border _host = new() { Padding = new Avalonia.Thickness(16) };
    private readonly TextBlock _stateBar = new() { FontSize = 12, Foreground = Brushes.LightGray };
    private int _busy;

    public LiveDesktopAppWindow(St2Native.Core.Workspace.SmalltalkWorkspace workspace, St2Native.Core.Ast.ClassNode appClass)
    {
        _workspace = workspace;
        _appClass = appClass;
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

        Closed += (_, _) =>
        {
            if (_workspace.Interpreter.Debugger.IsPaused)
                _workspace.Interpreter.Debugger.Resume(DebugStepAction.Abort);
        };

        _ = Task.Run(() => RunMvuCycleSync(() =>
        {
            _model = _workspace.Interpreter.SendMessage(_instance, "init");
        }));
    }

    private void RunMvuCycleSync(Action stateTransition)
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            return;

        try
        {
            stateTransition();

            var dispatchBlock = new NativeDispatchBlock(_workspace.Interpreter, msg =>
            {
                RunMvuCycleSync(() =>
                {
                    _model = _workspace.Interpreter.SendMessage(_instance, "update:model:", msg, _model);
                });
            });

            var rootWidget = _workspace.Interpreter.SendMessage(_instance, "view:dispatch:", _model, dispatchBlock);
            var stateText = "State: " + SmalltalkInterpreter.FormatValue(_model);

            Dispatcher.UIThread.Post(() =>
            {
                if (rootWidget is StWidgetNode w)
                    _host.Child = BuildControl(w);
                _stateBar.Text = stateText;
            });
        }
        catch (DebugAbortedException)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _stateBar.Text = "State: " + SmalltalkInterpreter.FormatValue(_model) + " (debug aborted)";
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                _stateBar.Text = $"Runtime error: {ex.Message}";
            });
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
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
                    btn.Click += (_, _) => _ = Task.Run(() =>
                    {
                        try { tapBlock.Value(); }
                        catch (DebugAbortedException) { }
                    });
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
