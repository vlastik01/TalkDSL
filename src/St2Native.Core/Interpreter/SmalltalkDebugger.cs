using System.Text;

namespace St2Native.Core.Interpreter;

public enum DebugStepAction
{
    Continue,
    StepInto,
    StepOver,
    StepOut,
    Abort
}

public sealed class DebugAbortedException : Exception
{
    public DebugAbortedException() : base("Smalltalk debug session aborted.") { }
}

public sealed record DebugVariableItem(string Name, string TypeName, string ValueDisplay);

public sealed record DebugFrameSnapshot(
    int Index,
    string DisplayName,
    string FilePath,
    int StartLine,
    string MethodSource,
    string CurrentStatement,
    int StatementIndex,
    int TotalStatements,
    IReadOnlyList<DebugVariableItem> Variables,
    Dictionary<string, object?> FrameEnv);

public sealed record DebugPauseSnapshot(
    string Reason,
    string LocationDisplay,
    string CurrentStatement,
    IReadOnlyList<DebugFrameSnapshot> CallStack);

public sealed class DebugFrame
{
    public string MethodDisplayName { get; init; } = string.Empty;
    public string ClassName { get; init; } = string.Empty;
    public string Selector { get; init; } = string.Empty;
    public bool IsClassSide { get; init; }
    public bool IsBlock { get; init; }
    public string FilePath { get; init; } = string.Empty;
    public int StartLine { get; init; }
    public string MethodSource { get; init; } = string.Empty;
    public string CurrentStatement { get; set; } = string.Empty;
    public int StatementIndex { get; set; }
    public int TotalStatements { get; set; }
    public Dictionary<string, object?> Env { get; init; } = new();
}

public sealed class SmalltalkDebugger
{
    private readonly object _lock = new();
    private readonly HashSet<string> _breakpoints = new(StringComparer.Ordinal);
    private readonly StringBuilder _transcript = new();

    private readonly AsyncLocal<List<DebugFrame>?> _frames = new();
    private readonly AsyncLocal<int> _suspendDepth = new();
    private readonly AsyncLocal<CancellationToken> _sessionToken = new();
    private volatile bool _shutdownRequested;

    private DebugStepAction _pendingMode = DebugStepAction.Continue;
    private int _stepTargetDepth = -1;
    private bool _breakOnNextStatement;

    private ManualResetEventSlim? _pauseGate;
    private DebugStepAction _resumeAction = DebugStepAction.Continue;

    public bool IsInteractiveAttached { get; set; }
    public bool TraceEnabled { get; set; }
    public bool IsPaused { get; private set; }
    public DebugPauseSnapshot? CurrentPause { get; private set; }

    public event Action<string>? TranscriptWritten;
    public event Action? TranscriptCleared;
    public event Action<string>? TraceLogged;
    public event Action<DebugPauseSnapshot>? Paused;
    public event Action? Resumed;
    public event Action? BreakpointsChanged;

    public bool IsSuspended => _suspendDepth.Value > 0;

    public IDisposable Suspend()
    {
        _suspendDepth.Value++;
        return new SuspendScope(this);
    }

    public IDisposable BindCancellation(CancellationToken token)
    {
        var previous = _sessionToken.Value;
        _sessionToken.Value = token;
        return new CancellationScope(this, previous);
    }

    public void RequestShutdown()
    {
        ManualResetEventSlim? gate;
        lock (_lock)
        {
            _shutdownRequested = true;
            _resumeAction = DebugStepAction.Abort;
            gate = _pauseGate;
        }
        gate?.Set();
    }

    private void ThrowIfCancelled()
    {
        if (_shutdownRequested || _sessionToken.Value.IsCancellationRequested)
            throw new DebugAbortedException();
    }

    private sealed class SuspendScope(SmalltalkDebugger owner) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner._suspendDepth.Value = Math.Max(0, owner._suspendDepth.Value - 1);
        }
    }

    private sealed class CancellationScope(SmalltalkDebugger owner, CancellationToken previous) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner._sessionToken.Value = previous;
        }
    }

    public static string MakeBreakpointKey(string className, string selector, bool isClassSide)
        => isClassSide ? $"{className} class>>{selector}" : $"{className}>>{selector}";

    public IReadOnlyList<string> GetBreakpoints()
    {
        lock (_lock)
            return _breakpoints.OrderBy(b => b, StringComparer.Ordinal).ToList();
    }

    public bool HasBreakpoint(string key)
    {
        lock (_lock)
            return _breakpoints.Contains(key);
    }

    public bool ToggleBreakpoint(string key)
    {
        bool added;
        lock (_lock)
        {
            if (!_breakpoints.Add(key))
            {
                _breakpoints.Remove(key);
                added = false;
            }
            else
            {
                added = true;
            }
        }
        BreakpointsChanged?.Invoke();
        return added;
    }

    public void RemoveBreakpoint(string key)
    {
        bool removed;
        lock (_lock)
            removed = _breakpoints.Remove(key);
        if (removed)
            BreakpointsChanged?.Invoke();
    }

    public void ClearBreakpoints()
    {
        lock (_lock)
            _breakpoints.Clear();
        BreakpointsChanged?.Invoke();
    }

    public void ArmStepInto()
    {
        lock (_lock)
        {
            _pendingMode = DebugStepAction.StepInto;
            _breakOnNextStatement = true;
            _stepTargetDepth = int.MaxValue;
        }
    }

    public void WriteTranscript(string text)
    {
        lock (_lock)
            _transcript.Append(text);
        TranscriptWritten?.Invoke(text);
    }

    public void ClearTranscript()
    {
        lock (_lock)
            _transcript.Clear();
        TranscriptCleared?.Invoke();
    }

    public string GetTranscriptText()
    {
        lock (_lock)
            return _transcript.ToString();
    }

    public void LogTrace(string message)
    {
        if (!TraceEnabled || IsSuspended) return;
        TraceLogged?.Invoke(message);
    }

    private List<DebugFrame> GetFrameList()
    {
        var list = _frames.Value;
        if (list is null)
        {
            list = new List<DebugFrame>();
            _frames.Value = list;
        }
        return list;
    }

    internal int CurrentDepth => _frames.Value?.Count ?? 0;

    internal void PushFrame(DebugFrame frame)
    {
        if (IsSuspended) return;
        var list = GetFrameList();
        list.Add(frame);

        if (TraceEnabled)
        {
            var indent = new string(' ', Math.Min(list.Count - 1, 10) * 2);
            TraceLogged?.Invoke($"{indent}→ {frame.MethodDisplayName}");
        }
    }

    internal void PopFrame(object? returnValue = null)
    {
        if (IsSuspended) return;
        var list = _frames.Value;
        if (list is null || list.Count == 0) return;

        var popped = list[^1];
        list.RemoveAt(list.Count - 1);

        if (TraceEnabled)
        {
            var indent = new string(' ', Math.Min(list.Count, 10) * 2);
            TraceLogged?.Invoke($"{indent}← {popped.MethodDisplayName} => {SmalltalkInterpreter.FormatValue(returnValue)}");
        }
    }

    internal void OnBeforeStatement(string statement, int statementIndex, int totalStatements, Dictionary<string, object?> env)
    {
        if (IsSuspended) return;
        ThrowIfCancelled();

        var frames = GetFrameList();
        DebugFrame activeFrame;
        if (frames.Count == 0)
        {
            activeFrame = new DebugFrame
            {
                MethodDisplayName = "<Workspace>",
                MethodSource = statement,
                Env = env
            };
            frames.Add(activeFrame);
        }
        else
        {
            activeFrame = frames[^1];
        }

        activeFrame.CurrentStatement = statement;
        activeFrame.StatementIndex = statementIndex;
        activeFrame.TotalStatements = totalStatements;

        if (TraceEnabled)
        {
            var indent = new string(' ', Math.Min(frames.Count, 10) * 2);
            TraceLogged?.Invoke($"{indent}· [{statementIndex + 1}/{totalStatements}] {statement}");
        }

        if (!IsInteractiveAttached) return;

        string? pauseReason = null;
        lock (_lock)
        {
            if (_breakOnNextStatement)
            {
                pauseReason = "Step";
                _breakOnNextStatement = false;
            }
            else if (statementIndex == 0 && !activeFrame.IsBlock && !string.IsNullOrEmpty(activeFrame.ClassName))
            {
                var key = MakeBreakpointKey(activeFrame.ClassName, activeFrame.Selector, activeFrame.IsClassSide);
                if (_breakpoints.Contains(key))
                    pauseReason = $"Breakpoint ({key})";
            }

            if (pauseReason is null)
            {
                if (_pendingMode == DebugStepAction.StepInto)
                    pauseReason = "Step Into";
                else if (_pendingMode == DebugStepAction.StepOver && frames.Count <= _stepTargetDepth)
                    pauseReason = "Step Over";
                else if (_pendingMode == DebugStepAction.StepOut && frames.Count < _stepTargetDepth)
                    pauseReason = "Step Out";
            }
        }

        if (pauseReason is not null)
            PauseHere(pauseReason, frames, statement);
    }

    internal void TriggerHalt(string reason = "self halt")
    {
        if (IsSuspended) return;
        ThrowIfCancelled();

        var frames = GetFrameList();
        var stmt = frames.Count > 0 ? frames[^1].CurrentStatement : reason;

        if (!IsInteractiveAttached)
        {
            WriteTranscript($"[HALT] {reason} at {(frames.Count > 0 ? frames[^1].MethodDisplayName : "<Workspace>")}\n");
            return;
        }

        PauseHere(reason, frames, stmt);
    }

    private void PauseHere(string reason, List<DebugFrame> frames, string statement)
    {
        var token = _sessionToken.Value;
        var snapshot = BuildSnapshot(reason, frames, statement);
        ManualResetEventSlim gate;
        int depthAtPause = frames.Count;

        lock (_lock)
        {
            if (_shutdownRequested || token.IsCancellationRequested)
                throw new DebugAbortedException();

            gate = new ManualResetEventSlim(false);
            _pauseGate = gate;
            _resumeAction = DebugStepAction.Continue;
            IsPaused = true;
            CurrentPause = snapshot;
        }

        Paused?.Invoke(snapshot);

        bool cancelled = false;
        try
        {
            gate.Wait(token);
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
        }

        DebugStepAction chosen;
        lock (_lock)
        {
            chosen = (cancelled || _shutdownRequested) ? DebugStepAction.Abort : _resumeAction;
            IsPaused = false;
            CurrentPause = null;
            _pauseGate = null;

            switch (chosen)
            {
                case DebugStepAction.Continue:
                    _pendingMode = DebugStepAction.Continue;
                    _stepTargetDepth = -1;
                    break;
                case DebugStepAction.StepInto:
                    _pendingMode = DebugStepAction.StepInto;
                    _stepTargetDepth = int.MaxValue;
                    break;
                case DebugStepAction.StepOver:
                    _pendingMode = DebugStepAction.StepOver;
                    _stepTargetDepth = depthAtPause;
                    break;
                case DebugStepAction.StepOut:
                    _pendingMode = DebugStepAction.StepOut;
                    _stepTargetDepth = depthAtPause;
                    break;
                case DebugStepAction.Abort:
                    _pendingMode = DebugStepAction.Continue;
                    _stepTargetDepth = -1;
                    break;
            }
        }

        gate.Dispose();
        Resumed?.Invoke();

        if (chosen == DebugStepAction.Abort)
            throw new DebugAbortedException();
    }

    public void Resume(DebugStepAction action)
    {
        ManualResetEventSlim? gate;
        lock (_lock)
        {
            _resumeAction = action;
            gate = _pauseGate;
        }
        gate?.Set();
    }

    public void ResetStepState()
    {
        lock (_lock)
        {
            _pendingMode = DebugStepAction.Continue;
            _stepTargetDepth = -1;
            _breakOnNextStatement = false;
        }
    }

    public object? EvaluateInFrame(SmalltalkInterpreter interpreter, DebugFrameSnapshot frame, string expression)
    {
        using (Suspend())
        {
            var evalEnv = new Dictionary<string, object?>(frame.FrameEnv);
            return interpreter.Evaluate(expression, evalEnv);
        }
    }

    private static DebugPauseSnapshot BuildSnapshot(string reason, List<DebugFrame> frames, string statement)
    {
        var stack = new List<DebugFrameSnapshot>(frames.Count);
        for (int i = frames.Count - 1; i >= 0; i--)
        {
            var f = frames[i];
            var vars = new List<DebugVariableItem>();
            foreach (var kv in f.Env
                .OrderBy(k => k.Key == "self" ? 0 : (k.Key == "super" ? 1 : 2))
                .ThenBy(k => k.Key, StringComparer.Ordinal))
            {
                vars.Add(new DebugVariableItem(
                    kv.Key,
                    DescribeType(kv.Value),
                    SmalltalkInterpreter.FormatValue(kv.Value)));
            }

            if (f.Env.TryGetValue("self", out var selfVal) && selfVal is StInstance inst)
            {
                foreach (var field in inst.Fields.OrderBy(k => k.Key, StringComparer.Ordinal))
                {
                    if (!f.Env.ContainsKey(field.Key))
                    {
                        vars.Add(new DebugVariableItem(
                            $"self.{field.Key}",
                            DescribeType(field.Value),
                            SmalltalkInterpreter.FormatValue(field.Value)));
                    }
                }
            }

            stack.Add(new DebugFrameSnapshot(
                Index: stack.Count,
                DisplayName: f.MethodDisplayName,
                FilePath: f.FilePath,
                StartLine: f.StartLine,
                MethodSource: f.MethodSource,
                CurrentStatement: f.CurrentStatement,
                StatementIndex: f.StatementIndex,
                TotalStatements: f.TotalStatements,
                Variables: vars,
                FrameEnv: new Dictionary<string, object?>(f.Env)));
        }

        var topLocation = stack.Count > 0 ? stack[0].DisplayName : "<Workspace>";
        return new DebugPauseSnapshot(reason, topLocation, statement, stack);
    }

    private static string DescribeType(object? value) => value switch
    {
        null => "UndefinedObject",
        StSymbol => "Symbol",
        SmalltalkInterpreter.SuperRef sref => string.IsNullOrEmpty(sref.StartClassName) ? "super" : $"super({sref.StartClassName})",
        StInstance inst => inst.ClassName,
        StBlock => "BlockClosure",
        StWidgetNode w => $"Widget({w.Kind})",
        Dictionary<object, object?> => "Dictionary",
        List<object?> => "Array",
        string => "String",
        bool => "Boolean",
        int => "SmallInteger",
        double => "Float",
        _ => value.GetType().Name
    };
}
