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
    Dictionary<string, object?> FrameEnv,
    string ClassName = "",
    string Selector = "",
    bool IsClassSide = false,
    int CurrentSourceLine = 0);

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
    public int CurrentSourceLine { get; set; }
    public Dictionary<string, object?> Env { get; init; } = new();
}

public sealed class SmalltalkDebugger
{
    private sealed class DebugExecutionContext
    {
        public string Label { get; set; } = "Main";
        public string? OriginSummary { get; set; }
        public List<DebugFrame> Frames { get; } = new();
        public DebugStepAction PendingMode { get; set; } = DebugStepAction.Continue;
        public int StepTargetDepth { get; set; } = -1;
        public bool BreakOnNextStatement { get; set; }
    }

    private readonly object _lock = new();
    private readonly SemaphoreSlim _pauseSerializer = new(1, 1);
    private readonly HashSet<string> _breakpoints = new(StringComparer.Ordinal);
    private readonly StringBuilder _transcript = new();

    private readonly AsyncLocal<DebugExecutionContext?> _execCtx = new();
    private readonly AsyncLocal<int> _suspendDepth = new();
    private readonly AsyncLocal<CancellationToken> _sessionToken = new();
    private volatile bool _shutdownRequested;

    private ManualResetEventSlim? _pauseGate;
    private DebugStepAction _resumeAction = DebugStepAction.Continue;

    private DebugExecutionContext GetContext()
    {
        var ctx = _execCtx.Value;
        if (ctx is null)
        {
            ctx = new DebugExecutionContext();
            _execCtx.Value = ctx;
        }
        return ctx;
    }

    public IDisposable BeginAsyncContext(string label, string? originSummary = null)
    {
        var previous = _execCtx.Value;
        var next = new DebugExecutionContext
        {
            Label = label,
            OriginSummary = originSummary
        };

        // A new Cmd/Task starts clean. Copying Step Into into the worker made the
        // next MVU turn pause on every statement, including methods that are not
        // the one the user is debugging. Breakpoints still fire in the worker.
        _execCtx.Value = next;
        return new AsyncContextScope(this, previous);
    }

    public string? CaptureOriginSummary()
    {
        var frames = _execCtx.Value?.Frames;
        if (frames is null || frames.Count == 0) return null;
        var top = frames[^1];
        return string.IsNullOrWhiteSpace(top.CurrentStatement)
            ? top.MethodDisplayName
            : $"{top.MethodDisplayName} ({top.CurrentStatement})";
    }

    private sealed class AsyncContextScope(SmalltalkDebugger owner, DebugExecutionContext? previous) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner._execCtx.Value = previous;
        }
    }

    public bool IsInteractiveAttached { get; set; }

    /// <summary>
    /// How to block until <see cref="Resume"/> while paused. The Live app hits
    /// <c>self halt</c> on the UI thread; a plain wait there never paints the
    /// Debugger tab. The browser installs a nested dispatcher loop. When null,
    /// the debugger waits on the calling thread.
    /// </summary>
    public Action<ManualResetEventSlim, CancellationToken>? WaitForResume { get; set; }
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
        lock (_lock)
        {
            _shutdownRequested = true;
            _resumeAction = DebugStepAction.Abort;
            // Set under the lock so Resume/Dispose cannot race on a disposed gate.
            try { _pauseGate?.Set(); }
            catch (ObjectDisposedException) { }
        }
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

    public static string MakeLineBreakpointKey(string className, string selector, bool isClassSide, int line)
        => MakeBreakpointKey(className, selector, isClassSide) + "@" + line;

    /// <summary>
    /// 1-based line in <paramref name="methodSource"/> equal to the first line of
    /// <paramref name="statement"/>. -1 when that text is not in the method.
    /// </summary>
    public readonly record struct StatementLineRange(int Start, int End);

    public static int FindStatementLine(string methodSource, string statement)
        => FindStatementLine(methodSource, statement, 1);

    public static int FindStatementLine(string methodSource, string statement, int searchFromLine)
    {
        if (string.IsNullOrEmpty(methodSource) || string.IsNullOrWhiteSpace(statement))
            return -1;

        var first = FirstNormalizedLine(statement);
        if (first.Length == 0)
            return -1;

        var lines = methodSource.Replace("\r\n", "\n").Split('\n');
        int from = Math.Max(1, searchFromLine);
        for (int i = from - 1; i < lines.Length; i++)
        {
            if (NormalizeStatementLine(lines[i]) == first)
                return i + 1;
        }

        return -1;
    }

    /// <summary>
    /// Source lines owned by each top-level statement. A later statement starts the
    /// search after the previous match so two identical lines stay distinct.
    /// </summary>
    public static IReadOnlyList<StatementLineRange> MapStatementRanges(
        string source, IReadOnlyList<string> statements, int searchFromLine = 1)
    {
        var lines = (source ?? string.Empty).Replace("\r\n", "\n").Split('\n');
        var ranges = new StatementLineRange[statements.Count];
        var starts = new int[statements.Count];
        int cursor = Math.Max(1, searchFromLine);
        for (int s = 0; s < statements.Count; s++)
        {
            var first = FirstNormalizedLine(statements[s]);
            int found = -1;
            if (first.Length > 0)
            {
                for (int i = cursor - 1; i < lines.Length; i++)
                {
                    if (NormalizeStatementLine(lines[i]) == first)
                    {
                        found = i + 1;
                        break;
                    }
                }
            }

            starts[s] = found;
            if (found > 0)
                cursor = found + 1;
        }

        for (int s = 0; s < statements.Count; s++)
        {
            if (starts[s] < 0)
            {
                ranges[s] = new StatementLineRange(-1, -1);
                continue;
            }

            int end = lines.Length;
            for (int n = s + 1; n < statements.Count; n++)
            {
                if (starts[n] > starts[s])
                {
                    end = starts[n] - 1;
                    break;
                }
            }

            ranges[s] = new StatementLineRange(starts[s], Math.Max(starts[s], end));
        }

        return ranges;
    }

    internal IReadOnlyList<StatementLineRange> MapExecutingStatementRanges(IReadOnlyList<string> statements)
    {
        var frames = GetContext().Frames;
        if (frames.Count == 0 || statements.Count == 0)
            return Array.Empty<StatementLineRange>();

        var active = frames[^1];
        var source = active.MethodSource ?? string.Empty;
        int searchFrom = 1;
        if (active.IsBlock)
        {
            for (int i = frames.Count - 2; i >= 0; i--)
            {
                if (frames[i].IsBlock)
                    continue;
                var owner = frames[i].MethodSource ?? string.Empty;
                if (owner.Length > 0)
                {
                    source = owner;
                    if (!string.IsNullOrEmpty(active.MethodSource))
                    {
                        var idx = owner.IndexOf(active.MethodSource, StringComparison.Ordinal);
                        if (idx >= 0)
                            searchFrom = CountNewlines(owner, idx) + 1;
                    }
                }
                break;
            }
        }

        return MapStatementRanges(source, statements, searchFrom);
    }

    public static int LineNumberOfBreakpoint(string methodKey, string breakpointKey)
    {
        var prefix = methodKey + "@";
        if (!breakpointKey.StartsWith(prefix, StringComparison.Ordinal))
            return -1;
        return int.TryParse(breakpointKey.AsSpan(prefix.Length), out var line) ? line : -1;
    }

    private static string FirstNormalizedLine(string statement)
    {
        var first = statement.Replace("\r\n", "\n").Split('\n')[0];
        return NormalizeStatementLine(first);
    }

    private static string NormalizeStatementLine(string line)
        => line.Trim().TrimEnd('.', ';').Trim();

    private static int CountNewlines(string text, int index)
    {
        int lines = 1;
        int limit = Math.Min(index, text.Length);
        for (int i = 0; i < limit; i++)
        {
            if (text[i] == '\n')
                lines++;
        }
        return lines;
    }

    /// <summary>
    /// True when <paramref name="line"/> sits inside a <c>[</c> block that opens
    /// after the start of <paramref name="startLine"/>. Those lines belong to the
    /// block when it runs, not to the statement that creates the block.
    /// </summary>
    public static bool LineIsInsideNestedBlock(string source, int startLine, int line)
    {
        if (startLine < 1 || line < startLine || string.IsNullOrEmpty(source))
            return false;

        var lines = source.Replace("\r\n", "\n").Split('\n');
        int depth = 0;
        bool inString = false;
        bool inComment = false;
        for (int i = startLine; i <= line && i <= lines.Length; i++)
        {
            int depthAtStart = depth;
            var text = lines[i - 1];
            for (int c = 0; c < text.Length; c++)
            {
                char ch = text[c];
                if (inComment)
                {
                    if (ch == '"')
                        inComment = false;
                    continue;
                }

                if (ch == '\'')
                {
                    if (inString && c + 1 < text.Length && text[c + 1] == '\'')
                    {
                        c++;
                        continue;
                    }
                    inString = !inString;
                    continue;
                }

                if (inString)
                    continue;
                if (ch == '"')
                {
                    inComment = true;
                    continue;
                }

                if (ch == '[')
                    depth++;
                else if (ch == ']' && depth > 0)
                    depth--;
            }

            if (i == line)
                return depthAtStart > 0;
        }

        return false;
    }

    private int FirstBreakpointInRange(string source, string methodKey, int start, int end)
    {
        if (start < 1)
            return -1;
        if (end < start)
            end = start;
        for (int line = start; line <= end; line++)
        {
            if (LineIsInsideNestedBlock(source, start, line))
                continue;
            if (_breakpoints.Contains(methodKey + "@" + line))
                return line;
        }
        return -1;
    }

    private static bool IsBuiltInFrame(DebugFrame frame)
        => string.Equals(frame.FilePath, "<built-in>", StringComparison.Ordinal);

    private static bool IsWorkspaceFrame(DebugFrame frame)
        => string.Equals(frame.MethodDisplayName, "<Workspace>", StringComparison.Ordinal);

    private static bool IsAppFrame(DebugFrame frame)
        => !string.IsNullOrEmpty(frame.FilePath)
            && !IsBuiltInFrame(frame)
            && frame.FilePath.EndsWith(".st", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Step Into/Over stops on Workspace snippets and user <c>.st</c> methods.
    /// Built-in catalog methods are skipped so a step does not land in runtime code.
    /// </summary>
    private static bool IsStepTarget(List<DebugFrame> frames, DebugFrame active)
    {
        if (IsBuiltInFrame(active))
            return false;

        if (!active.IsBlock)
            return IsAppFrame(active) || IsWorkspaceFrame(active);

        for (int i = frames.Count - 2; i >= 0; i--)
        {
            if (frames[i].IsBlock)
                continue;
            if (IsBuiltInFrame(frames[i]))
                return false;
            return IsAppFrame(frames[i]) || IsWorkspaceFrame(frames[i]);
        }

        return false;
    }

    /// <summary>
    /// User method that owns this statement. Built-in frames, and blocks nested
    /// under them, return null so the debugger does not pause outside the app.
    /// </summary>
    private static DebugFrame? OwningAppFrame(List<DebugFrame> frames, DebugFrame active)
    {
        if (!active.IsBlock)
            return IsAppFrame(active) ? active : null;

        for (int i = frames.Count - 2; i >= 0; i--)
        {
            if (frames[i].IsBlock)
                continue;
            return IsAppFrame(frames[i]) ? frames[i] : null;
        }

        return null;
    }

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
        var ctx = GetContext();
        lock (_lock)
        {
            ctx.PendingMode = DebugStepAction.StepInto;
            ctx.BreakOnNextStatement = true;
            ctx.StepTargetDepth = int.MaxValue;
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

    private List<DebugFrame> GetFrameList() => GetContext().Frames;

    internal int CurrentDepth => _execCtx.Value?.Frames.Count ?? 0;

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
        var list = _execCtx.Value?.Frames;
        if (list is null || list.Count == 0) return;

        var popped = list[^1];
        list.RemoveAt(list.Count - 1);

        if (TraceEnabled)
        {
            var indent = new string(' ', Math.Min(list.Count, 10) * 2);
            TraceLogged?.Invoke($"{indent}← {popped.MethodDisplayName} => {SmalltalkInterpreter.FormatValue(returnValue)}");
        }
    }

    internal void OnBeforeStatement(
        string statement,
        int statementIndex,
        int totalStatements,
        Dictionary<string, object?> env,
        int sourceLineStart = -1,
        int sourceLineEnd = -1,
        bool entryOnly = false,
        bool allowMethodBreakpoint = true)
    {
        if (IsSuspended) return;
        ThrowIfCancelled();

        var ctx = GetContext();
        var frames = ctx.Frames;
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
            var tag = ctx.Label == "Main" ? string.Empty : $"[{ctx.Label}] ";
            TraceLogged?.Invoke($"{indent}· {tag}[{statementIndex + 1}/{totalStatements}] {statement}");
        }

        if (!IsInteractiveAttached) return;

        // Catalog primitives live in <built-in> methods. Stepping through them
        // looks like a halt outside the app, so leave the step armed and wait
        // for the next statement that belongs to user .st code or the Workspace.
        var appFrame = OwningAppFrame(frames, activeFrame);
        var stepTarget = IsStepTarget(frames, activeFrame);
        if (appFrame is null && !stepTarget)
            return;

        string? pauseReason = null;
        int hitLine = -1;
        lock (_lock)
        {
            var methodKey = appFrame is null
                ? string.Empty
                : MakeBreakpointKey(appFrame.ClassName, appFrame.Selector, appFrame.IsClassSide);

            if (allowMethodBreakpoint
                && appFrame is not null
                && statementIndex == 0
                && !activeFrame.IsBlock
                && _breakpoints.Contains(methodKey))
            {
                pauseReason = $"Breakpoint ({methodKey})";
            }

            // A cascade is one Smalltalk statement. Line breakpoints and steps
            // are reported for each `;` part so several lines in one method can stop.
            if (!entryOnly && pauseReason is null && stepTarget && ctx.BreakOnNextStatement)
            {
                pauseReason = "Step";
                ctx.BreakOnNextStatement = false;
            }

            if (!entryOnly && pauseReason is null && appFrame is not null)
            {
                var source = appFrame.MethodSource ?? string.Empty;
                if (sourceLineStart > 0)
                {
                    hitLine = FirstBreakpointInRange(
                        source, methodKey, sourceLineStart, sourceLineEnd < sourceLineStart ? sourceLineStart : sourceLineEnd);
                }
                else
                {
                    var line = FindStatementLine(source, statement);
                    if (line > 0)
                    {
                        int partLines = Math.Max(1, statement.Replace("\r\n", "\n").Split('\n').Length);
                        hitLine = FirstBreakpointInRange(source, methodKey, line, line + partLines - 1);
                    }
                }

                if (hitLine > 0)
                    pauseReason = $"Breakpoint ({methodKey}@{hitLine})";
            }

            if (!entryOnly && pauseReason is null && stepTarget)
            {
                if (ctx.PendingMode == DebugStepAction.StepInto)
                    pauseReason = "Step Into";
                else if (ctx.PendingMode == DebugStepAction.StepOver && frames.Count <= ctx.StepTargetDepth)
                    pauseReason = "Step Over";
                else if (ctx.PendingMode == DebugStepAction.StepOut && frames.Count < ctx.StepTargetDepth)
                    pauseReason = "Step Out";
            }
        }

        if (pauseReason is null)
            return;

        var shown = FindStatementLine(activeFrame.MethodSource, statement);
        activeFrame.CurrentSourceLine = hitLine > 0 && !activeFrame.IsBlock ? hitLine : Math.Max(0, shown);
        PauseHere(pauseReason, ctx, statement);
    }

    internal void TriggerHalt(string reason = "self halt")
    {
        if (IsSuspended) return;
        ThrowIfCancelled();

        var ctx = GetContext();
        var frames = ctx.Frames;
        var stmt = frames.Count > 0 ? frames[^1].CurrentStatement : reason;

        if (!IsInteractiveAttached)
        {
            WriteTranscript($"[HALT] {reason} at {(frames.Count > 0 ? frames[^1].MethodDisplayName : "<Workspace>")}\n");
            return;
        }

        PauseHere(reason, ctx, stmt);
    }

    private void PauseHere(string reason, DebugExecutionContext ctx, string statement)
    {
        var token = _sessionToken.Value;
        try
        {
            _pauseSerializer.Wait(token);
        }
        catch (OperationCanceledException)
        {
            throw new DebugAbortedException();
        }

        try
        {
            var frames = ctx.Frames;
            var taggedReason = ctx.Label == "Main" ? reason : $"{reason} [{ctx.Label}]";
            var snapshot = BuildSnapshot(taggedReason, ctx, frames, statement);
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
                var wait = WaitForResume;
                if (wait is null)
                    gate.Wait(token);
                else
                    wait(gate, token);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }

            DebugStepAction chosen;
            ManualResetEventSlim? toDispose;
            lock (_lock)
            {
                chosen = (cancelled || _shutdownRequested) ? DebugStepAction.Abort : _resumeAction;
                IsPaused = false;
                CurrentPause = null;
                // Drop the public gate reference before Dispose so Resume cannot Set a disposed event.
                toDispose = _pauseGate;
                _pauseGate = null;

                switch (chosen)
                {
                    case DebugStepAction.Continue:
                        ctx.PendingMode = DebugStepAction.Continue;
                        ctx.BreakOnNextStatement = false;
                        ctx.StepTargetDepth = -1;
                        break;
                    case DebugStepAction.StepInto:
                        ctx.PendingMode = DebugStepAction.StepInto;
                        ctx.BreakOnNextStatement = false;
                        ctx.StepTargetDepth = int.MaxValue;
                        break;
                    case DebugStepAction.StepOver:
                        ctx.PendingMode = DebugStepAction.StepOver;
                        ctx.BreakOnNextStatement = false;
                        ctx.StepTargetDepth = depthAtPause;
                        break;
                    case DebugStepAction.StepOut:
                        ctx.PendingMode = DebugStepAction.StepOut;
                        ctx.BreakOnNextStatement = false;
                        ctx.StepTargetDepth = depthAtPause;
                        break;
                    case DebugStepAction.Abort:
                        ctx.PendingMode = DebugStepAction.Continue;
                        ctx.BreakOnNextStatement = false;
                        ctx.StepTargetDepth = -1;
                        break;
                }
            }

            toDispose?.Dispose();
            Resumed?.Invoke();

            if (chosen == DebugStepAction.Abort)
                throw new DebugAbortedException();
        }
        finally
        {
            _pauseSerializer.Release();
        }
    }

    public void Resume(DebugStepAction action)
    {
        lock (_lock)
        {
            // Ignore duplicate F10 / button+key after the pause already resumed.
            if (!IsPaused || _pauseGate is null)
                return;

            _resumeAction = action;
            try { _pauseGate.Set(); }
            catch (ObjectDisposedException) { }
        }
    }

    /// <summary>
    /// Clears pending step mode for the current async execution context.
    /// Skips while paused or while a step session is active so live MVU
    /// update→view / queue cycles do not kill Step Into/Over mid-session.
    /// Pass <paramref name="force"/> when starting a fresh Do It / Debug It.
    /// </summary>
    public void ResetStepState(bool force = false)
    {
        if (!force && IsPaused)
            return;

        var ctx = _execCtx.Value;
        if (ctx is null) return;
        lock (_lock)
        {
            if (!force)
            {
                if (ctx.BreakOnNextStatement)
                    return;
                if (ctx.PendingMode is DebugStepAction.StepInto
                    or DebugStepAction.StepOver
                    or DebugStepAction.StepOut)
                    return;
            }

            ctx.PendingMode = DebugStepAction.Continue;
            ctx.StepTargetDepth = -1;
            ctx.BreakOnNextStatement = false;
        }
    }

    public bool HasActiveStepSession
    {
        get
        {
            var ctx = _execCtx.Value;
            if (ctx is null) return false;
            lock (_lock)
            {
                return ctx.BreakOnNextStatement
                    || ctx.PendingMode is DebugStepAction.StepInto
                        or DebugStepAction.StepOver
                        or DebugStepAction.StepOut;
            }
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

    private static DebugPauseSnapshot BuildSnapshot(string reason, DebugExecutionContext ctx, List<DebugFrame> frames, string statement)
    {
        var stack = new List<DebugFrameSnapshot>(frames.Count + 1);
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
                    SmalltalkInterpreter.FormatValuePretty(kv.Value)));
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
                            SmalltalkInterpreter.FormatValuePretty(field.Value)));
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
                FrameEnv: new Dictionary<string, object?>(f.Env),
                ClassName: f.ClassName,
                Selector: f.Selector,
                IsClassSide: f.IsClassSide,
                CurrentSourceLine: f.CurrentSourceLine));
        }

        if (!string.IsNullOrWhiteSpace(ctx.OriginSummary))
        {
            stack.Add(new DebugFrameSnapshot(
                Index: stack.Count,
                DisplayName: $"--- Async boundary: {ctx.Label} ---",
                FilePath: string.Empty,
                StartLine: 0,
                MethodSource: $"Origin: {ctx.OriginSummary}",
                CurrentStatement: ctx.OriginSummary,
                StatementIndex: 0,
                TotalStatements: 0,
                Variables: Array.Empty<DebugVariableItem>(),
                FrameEnv: new Dictionary<string, object?>()));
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
        StTask => "Task",
        StCmd => "Cmd",
        StSub => "Sub",
        StTransition => "Transition",
        StOption => "Option",
        StResult => "Result",
        Dictionary<object, object?> => "Dictionary",
        List<object?> => "Array",
        string => "String",
        bool => "Boolean",
        int => "SmallInteger",
        double => "Float",
        _ => value.GetType().Name
    };
}
