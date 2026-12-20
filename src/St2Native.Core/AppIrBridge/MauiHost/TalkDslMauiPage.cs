using St2Native.Core.Interpreter;
using St2Native.Core.Workspace;

namespace TalkDsl.MauiHost;

/// <summary>
/// MAUI page that runs a TalkDSL MVU app: init, view, dispatch, update.
/// The AppIr → MAUI writer copies this file into the generated project.
/// </summary>
public sealed class TalkDslMauiPage : ContentPage
{
    private readonly string _projectRoot;
    private readonly string _appClass;
    private readonly ScrollView _scroll = new();
    private SmalltalkWorkspace? _workspace;
    private StInstance? _instance;
    private object? _model;
    private bool _rendering;

    public TalkDslMauiPage(string projectRoot, string appClass)
    {
        _projectRoot = projectRoot;
        _appClass = appClass;
        Title = appClass;
        Content = _scroll;
        Loaded += (_, _) => Start();
    }

    private void Start()
    {
        try
        {
            _workspace = new SmalltalkWorkspace(_projectRoot);
            _instance = _workspace.Interpreter.Instantiate(_appClass);
            var (model, cmd) = StTransition.Unwrap(_workspace.Interpreter.SendMessage(_instance, "init"));
            _model = model;
            Render();
            RunCommand(cmd);
        }
        catch (Exception ex)
        {
            Content = new ScrollView
            {
                Content = new Label
                {
                    Text = "TalkDSL MAUI host failed:\n" + ex,
                    Margin = new Thickness(16)
                }
            };
        }
    }

    internal void Dispatch(object? msg)
    {
        if (_workspace is null || _instance is null) return;
        var (model, cmd) = StTransition.Unwrap(
            _workspace.Interpreter.SendMessage(_instance, "update:model:", msg, _model));
        _model = model;
        Render();
        RunCommand(cmd);
    }

    private void Render()
    {
        if (_workspace is null || _instance is null || _rendering) return;
        _rendering = true;
        try
        {
            var dispatch = new NativeDispatchBlock(_workspace.Interpreter, msg =>
                MainThread.BeginInvokeOnMainThread(() => Dispatch(msg)));
            var root = _workspace.Interpreter.SendMessage(_instance, "view:dispatch:", _model, dispatch);
            _scroll.Content = root is StWidgetNode node
                ? TalkDslMauiRenderer.Build(node, _projectRoot, Dispatch)
                : new Label { Text = root?.ToString() ?? "Empty view", Margin = new Thickness(16) };
        }
        finally
        {
            _rendering = false;
        }
    }

    private void RunCommand(StCmd cmd)
    {
        if (cmd.Kind == StCmdKind.None) return;
        if (cmd.Kind == StCmdKind.Batch)
        {
            foreach (var child in cmd.Commands) RunCommand(child);
            return;
        }
        if (cmd.Kind == StCmdKind.OfMsg)
        {
            Dispatch(cmd.Message);
            return;
        }
        if (cmd.Kind == StCmdKind.Delay)
        {
            _ = Task.Delay(Math.Max(0, cmd.DelayMs)).ContinueWith(_ =>
                MainThread.BeginInvokeOnMainThread(() => Dispatch(cmd.Message)));
            return;
        }
        if (cmd.Task is null) return;
        _ = cmd.Task.InnerTask.ContinueWith(t =>
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (t.IsFaulted)
                {
                    if (cmd.OnError is not null)
                        Dispatch(cmd.OnError.Value(t.Exception?.GetBaseException().Message));
                    return;
                }
                if (cmd.OnSuccess is not null)
                    Dispatch(cmd.OnSuccess.Value(t.Result));
            });
        });
    }

    private sealed class NativeDispatchBlock : StBlock
    {
        private readonly Action<object?> _onDispatch;

        public NativeDispatchBlock(SmalltalkInterpreter interpreter, Action<object?> onDispatch)
            : base(new List<string> { "msg" }, "", new Dictionary<string, object?>(), interpreter)
            => _onDispatch = onDispatch;

        public override object? Value(params object?[] args)
        {
            _onDispatch(args.ElementAtOrDefault(0));
            return null;
        }
    }
}
