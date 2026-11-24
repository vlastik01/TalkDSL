using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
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
                    var sel = WorkspaceEditor.SelectedText;
                    if (!string.IsNullOrWhiteSpace(sel))
                    {
                        var res = vm.Workspace.Interpreter.Evaluate(sel);
                        var insert = $" \"=> {res ?? "nil"}\"";
                        WorkspaceEditor.Document.Insert(WorkspaceEditor.SelectionStart + WorkspaceEditor.SelectionLength, insert);
                        ke.Handled = true;
                    }
                }
            };

            RunDesktopAppButton.Click += (_, _) => LaunchLiveApp(vm);
        };
    }

    private void LaunchLiveApp(SystemBrowserViewModel vm)
    {
        var entryName = vm.Workspace.LastResolvedSpec?.Definition.EntryClass
                        ?? vm.SelectedClass?.Name
                        ?? "CounterApp";

        var appCls = vm.Workspace.Classes.FirstOrDefault(c => c.Name == entryName && c.SuperclassName == "SmalltalkMVUApp")
                     ?? vm.Workspace.Classes.FirstOrDefault(c => c.SuperclassName == "SmalltalkMVUApp");

        if (appCls is null)
        {
            vm.StatusMessage = $"No SmalltalkMVUApp subclass found for entry '{entryName}'.";
            return;
        }

        var win = new LiveDesktopAppWindow(vm.Workspace, appCls);
        win.Show(this);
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

    public LiveDesktopAppWindow(St2Native.Core.Workspace.SmalltalkWorkspace workspace, St2Native.Core.Ast.ClassNode appClass)
    {
        _workspace = workspace;
        _appClass = appClass;
        Title = $"Live SmallSharp App — {appClass.Name}";
        Width = 520;
        Height = 420;

        _instance = _workspace.Interpreter.Instantiate(appClass.Name);
        _model = _workspace.Interpreter.SendMessage(_instance, "init");

        var dock = new DockPanel();
        var footer = new Border { Background = Brushes.Black, Padding = new Avalonia.Thickness(10, 6), Child = _stateBar };
        DockPanel.SetDock(footer, Dock.Bottom);
        dock.Children.Add(footer);
        dock.Children.Add(_host);
        Content = dock;

        Render();
    }

    private void Render()
    {
        var rootWidget = _workspace.Interpreter.SendMessage(_instance, "view:dispatch:", _model, new NativeDispatchBlock(_workspace.Interpreter, msg =>
        {
            _model = _workspace.Interpreter.SendMessage(_instance, "update:model:", msg, _model);
            Render();
        }));

        if (rootWidget is StWidgetNode w)
            _host.Child = BuildControl(w);

        if (_model is Dictionary<object, object?> d)
            _stateBar.Text = "State: " + string.Join(", ", d.Select(kv => $"{kv.Key}: {kv.Value}"));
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
                    btn.Click += (_, _) => tapBlock.Value();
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
