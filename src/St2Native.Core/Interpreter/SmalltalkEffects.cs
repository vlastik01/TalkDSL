using System.Collections.Concurrent;

namespace St2Native.Core.Interpreter;

public enum StSubKind
{
    None,
    Batch,
    Every
}

/// <summary>
/// Declarative recurring MVU subscription descriptor returned by <c>subscriptions: model</c>.
/// </summary>
public sealed class StSub
{
    public static readonly StSub None = new(StSubKind.None);

    public StSubKind Kind { get; }
    public string Key { get; }
    public int IntervalMs { get; }
    public object? Message { get; }
    public IReadOnlyList<StSub> Subscriptions { get; }

    private StSub(
        StSubKind kind,
        string key = "",
        int intervalMs = 0,
        object? message = null,
        IReadOnlyList<StSub>? subscriptions = null)
    {
        Kind = kind;
        Key = key;
        IntervalMs = intervalMs;
        Message = message;
        Subscriptions = subscriptions ?? Array.Empty<StSub>();
    }

    public static StSub Every(string key, int intervalMs, object? msg)
    {
        var normalizedKey = string.IsNullOrWhiteSpace(key) ? "__sub_every" : key;
        return new StSub(StSubKind.Every, key: normalizedKey, intervalMs: Math.Max(10, intervalMs), message: msg);
    }

    public static StSub Batch(IEnumerable<object?> items)
    {
        var subs = items.OfType<StSub>().Where(s => s.Kind != StSubKind.None).ToList();
        return subs.Count == 0 ? None : new StSub(StSubKind.Batch, subscriptions: subs);
    }

    /// <summary>
    /// Flattens nested batches into a key-deduplicated map of active leaf subscriptions.
    /// </summary>
    public Dictionary<string, StSub> FlattenByKey()
    {
        var result = new Dictionary<string, StSub>(StringComparer.Ordinal);
        Collect(this, result);
        return result;
    }

    private static void Collect(StSub sub, Dictionary<string, StSub> acc)
    {
        switch (sub.Kind)
        {
            case StSubKind.Every:
                acc[sub.Key] = sub;
                break;
            case StSubKind.Batch:
                foreach (var child in sub.Subscriptions)
                    Collect(child, acc);
                break;
        }
    }

    public override string ToString() => Kind switch
    {
        StSubKind.None => "Sub none",
        StSubKind.Batch => $"Sub batch: ({Subscriptions.Count})",
        StSubKind.Every => $"Sub key: #{Key} every: {IntervalMs} dispatch: {SmalltalkInterpreter.FormatValue(Message)}",
        _ => "Sub"
    };
}

/// <summary>
/// Manages keyed background <see cref="StCmd"/> tasks and diffed recurring <see cref="StSub"/> timers
/// for an MVU runtime host, feeding resulting messages back into a serialized dispatch callback.
/// </summary>
public sealed class StEffectRunner : IDisposable
{
    private sealed record ActiveSubEntry(int IntervalMs, string MessageSignature, CancellationTokenSource Cts);

    private readonly SmalltalkInterpreter _interpreter;
    private readonly Action<object?> _dispatch;
    private readonly CancellationTokenSource _runnerCts;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _activeCmds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ActiveSubEntry> _activeSubs = new(StringComparer.Ordinal);
    private readonly object _subLock = new();
    private volatile bool _disposed;

    /// <summary>
    /// Optional host hook for <see cref="StCmdKind.Animate"/> (Live Avalonia plays registered widget chrome).
    /// </summary>
    public Action<string>? AnimateKeyHandler { get; set; }

    /// <summary>
    /// Optional host hook for <see cref="StCmdKind.Swipe"/> — (animationKey, position).
    /// Live scrubs the keyed carousel Offset like a finger swipe.
    /// </summary>
    public Action<string, int>? SwipeHandler { get; set; }

    public StEffectRunner(
        SmalltalkInterpreter interpreter,
        Action<object?> dispatch,
        CancellationToken externalToken = default)
    {
        _interpreter = interpreter;
        _dispatch = dispatch;
        _runnerCts = externalToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(externalToken)
            : new CancellationTokenSource();
    }

    public int ActiveCommandCount => _activeCmds.Count;

    public int ActiveSubscriptionCount
    {
        get
        {
            lock (_subLock)
                return _activeSubs.Count;
        }
    }

    public event Action? StateChanged;

    public void Execute(StCmd cmd)
    {
        if (_disposed || cmd.Kind == StCmdKind.None) return;

        switch (cmd.Kind)
        {
            case StCmdKind.OfMsg:
                _dispatch(cmd.Message);
                break;

            case StCmdKind.Batch:
                foreach (var child in cmd.Commands)
                    Execute(child);
                break;

            case StCmdKind.Animate:
                if (!string.IsNullOrEmpty(cmd.Key))
                    AnimateKeyHandler?.Invoke(cmd.Key);
                break;

            case StCmdKind.Swipe:
                if (!string.IsNullOrEmpty(cmd.Key) && SwipeHandler is not null)
                {
                    var pos = cmd.Message switch
                    {
                        int i => i,
                        long l => (int)l,
                        double d => (int)Math.Round(d),
                        float f => (int)Math.Round(f),
                        _ => Convert.ToInt32(cmd.Message ?? 0)
                    };
                    SwipeHandler.Invoke(cmd.Key, pos);
                }
                break;

            case StCmdKind.Cancel:
                if (!string.IsNullOrEmpty(cmd.Key) && _activeCmds.TryRemove(cmd.Key, out var existing))
                {
                    SafeCancelAndDispose(existing);
                    StateChanged?.Invoke();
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
                        if (!ct.IsCancellationRequested && !_disposed)
                            _dispatch(cmd.Message);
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

            case StCmdKind.RunBlock when cmd.WorkBlock is not null:
            {
                var cts = RegisterCommandCts(cmd.Key, out var trackingKey);
                var ct = cts.Token;
                var ctxLabel = string.IsNullOrEmpty(cmd.Key) ? "Cmd run" : $"Cmd #{cmd.Key}";
                var origin = cmd.OriginSummary ?? _interpreter.Debugger.CaptureOriginSummary();

                _ = Task.Run(() =>
                {
                    try
                    {
                        object? val;
                        using (_interpreter.Debugger.BeginAsyncContext(ctxLabel, origin))
                        using (_interpreter.Debugger.BindCancellation(ct))
                        {
                            ct.ThrowIfCancellationRequested();
                            try
                            {
                                val = cmd.WorkBlock.Value();
                            }
                            catch (SmalltalkInterpreter.NonLocalReturn)
                            {
                                throw new InvalidOperationException("Non-local return (^) cannot escape a Cmd run: block.");
                            }
                        }

                        if (ct.IsCancellationRequested || _disposed) return;

                        if (cmd.OnSuccess is not null)
                        {
                            object? nextMsg;
                            using (_interpreter.Debugger.BeginAsyncContext($"{ctxLabel} onSuccess", origin))
                            using (_interpreter.Debugger.BindCancellation(ct))
                            {
                                nextMsg = cmd.OnSuccess.Value(val);
                            }

                            if (!ct.IsCancellationRequested && !_disposed && nextMsg is not null)
                                _dispatch(nextMsg);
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
                        if (ct.IsCancellationRequested || _disposed) return;
                        if (cmd.OnError is not null)
                        {
                            object? errMsg;
                            using (_interpreter.Debugger.BeginAsyncContext($"{ctxLabel} onError", origin))
                            using (_interpreter.Debugger.BindCancellation(ct))
                            {
                                errMsg = cmd.OnError.Value(StTask.UnwrapError(ex));
                            }

                            if (!ct.IsCancellationRequested && !_disposed && errMsg is not null)
                                _dispatch(errMsg);
                        }
                    }
                    finally
                    {
                        ReleaseCommandCts(trackingKey, cts);
                    }
                });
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
                        if (ct.IsCancellationRequested || _disposed) return;

                        if (cmd.OnSuccess is not null)
                        {
                            object? nextMsg;
                            using (_interpreter.Debugger.BeginAsyncContext($"{ctxLabel} onSuccess", task.OriginSummary))
                            using (_interpreter.Debugger.BindCancellation(ct))
                            {
                                nextMsg = cmd.OnSuccess.Value(val);
                            }

                            if (!ct.IsCancellationRequested && !_disposed && nextMsg is not null)
                                _dispatch(nextMsg);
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
                        if (ct.IsCancellationRequested || _disposed) return;
                        if (cmd.OnError is not null)
                        {
                            object? errMsg;
                            using (_interpreter.Debugger.BeginAsyncContext($"{ctxLabel} onError", task.OriginSummary))
                            using (_interpreter.Debugger.BindCancellation(ct))
                            {
                                errMsg = cmd.OnError.Value(StTask.UnwrapError(ex));
                            }

                            if (!ct.IsCancellationRequested && !_disposed && errMsg is not null)
                                _dispatch(errMsg);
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

    public void ReconcileSubscriptions(StSub? sub)
    {
        if (_disposed) return;

        var desired = (sub ?? StSub.None).FlattenByKey();
        bool changed = false;

        lock (_subLock)
        {
            if (_disposed) return;

            var toRemove = _activeSubs.Keys.Where(k => !desired.ContainsKey(k)).ToList();
            foreach (var key in toRemove)
            {
                if (_activeSubs.Remove(key, out var removed))
                {
                    SafeCancelAndDispose(removed.Cts);
                    changed = true;
                }
            }

            foreach (var (key, spec) in desired)
            {
                var sig = SmalltalkInterpreter.FormatValue(spec.Message);
                if (_activeSubs.TryGetValue(key, out var existing))
                {
                    if (existing.IntervalMs == spec.IntervalMs && string.Equals(existing.MessageSignature, sig, StringComparison.Ordinal))
                        continue;

                    SafeCancelAndDispose(existing.Cts);
                    _activeSubs.Remove(key);
                }

                var cts = CancellationTokenSource.CreateLinkedTokenSource(_runnerCts.Token);
                _activeSubs[key] = new ActiveSubEntry(spec.IntervalMs, sig, cts);
                StartEverySubscription(spec, cts.Token);
                changed = true;
            }
        }

        if (changed)
            StateChanged?.Invoke();
    }

    private void StartEverySubscription(StSub spec, CancellationToken ct)
    {
        _ = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(spec.IntervalMs));
            try
            {
                while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    if (ct.IsCancellationRequested || _disposed) break;
                    _dispatch(spec.Message);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }, ct);
    }

    private CancellationTokenSource RegisterCommandCts(string? key, out string trackingKey)
    {
        trackingKey = string.IsNullOrEmpty(key) ? $"__anon_{Guid.NewGuid():N}" : key;
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_runnerCts.Token);

        if (!string.IsNullOrEmpty(key) && _activeCmds.TryGetValue(key, out var previous))
            SafeCancel(previous);

        _activeCmds[trackingKey] = cts;
        StateChanged?.Invoke();
        return cts;
    }

    private void ReleaseCommandCts(string trackingKey, CancellationTokenSource cts)
    {
        if (_activeCmds.TryGetValue(trackingKey, out var current) && ReferenceEquals(current, cts))
            _activeCmds.TryRemove(trackingKey, out _);
        SafeDispose(cts);
        StateChanged?.Invoke();
    }

    public void CancelAll()
    {
        foreach (var kv in _activeCmds.ToArray())
        {
            if (_activeCmds.TryRemove(kv.Key, out var cts))
                SafeCancelAndDispose(cts);
        }

        lock (_subLock)
        {
            foreach (var entry in _activeSubs.Values)
                SafeCancelAndDispose(entry.Cts);
            _activeSubs.Clear();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SafeCancel(_runnerCts);
        CancelAll();
        SafeDispose(_runnerCts);
    }

    private static void SafeCancel(CancellationTokenSource cts)
    {
        try { cts.Cancel(); } catch (ObjectDisposedException) { }
    }

    private static void SafeDispose(CancellationTokenSource cts)
    {
        try { cts.Dispose(); } catch (ObjectDisposedException) { }
    }

    private static void SafeCancelAndDispose(CancellationTokenSource cts)
    {
        SafeCancel(cts);
        SafeDispose(cts);
    }
}
