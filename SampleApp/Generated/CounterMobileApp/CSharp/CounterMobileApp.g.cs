#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace SmallSharp.Generated;

// =========================================================================
// SmallSharp C# NativeAOT Runtime
// =========================================================================

public class SmallSharpObject
{
    public virtual object? Yourself() => this;
}

public abstract class SmallSharpMVUApp : SmallSharpObject
{
    public virtual object? Init() => SmallSharpRuntime.Dict();
    public virtual object? UpdateModel(object? msg, object? model) => model;
    public virtual object? ViewDispatch(object? model, object? dispatch) => new SmallSharpWidget("VerticalStack");
    public virtual object? Subscriptions(object? model) => SmallSharpSub.None;
}

public readonly record struct SmallSharpSymbol(string Name)
{
    public override string ToString() => $"#{Name}";
}

public sealed class SmallSharpWidget
{
    public string Kind { get; }
    public Dictionary<string, object?> Props { get; } = new(StringComparer.Ordinal);
    public List<SmallSharpWidget> Children { get; } = new();

    public SmallSharpWidget(string kind) => Kind = kind;

    public object? GetProp(string key)
    {
        if (Props.TryGetValue(key, out var exact)) return exact;
        foreach (var kv in Props)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        }
        return null;
    }

    public string StringProp(string key, string fallback = "")
        => GetProp(key) is { } v ? SmallSharpRuntime.AsString(v) : fallback;

    public double DoubleProp(string key, double fallback = 0.0)
        => GetProp(key) is { } v ? SmallSharpRuntime.Double(v) : fallback;

    public bool TryGetDoubleProp(string key, out double value)
    {
        var raw = GetProp(key);
        if (raw is not null)
        {
            value = SmallSharpRuntime.Double(raw);
            return true;
        }
        value = 0.0;
        return false;
    }

    public bool BoolProp(string key) => SmallSharpRuntime.Bool(GetProp(key));

    public override string ToString() => $"a {Kind}(children: {Children.Count})";
}

public static class SmallSharpRuntime
{
    public static object? WidgetProp(object? target, string key, object? value)
    {
        if (target is SmallSharpWidget w)
        {
            w.Props[key] = value;
            return w;
        }
        return target;
    }

    public static object? WidgetFlag(object? target, string flag)
    {
        if (target is SmallSharpWidget w)
        {
            w.Props[flag] = true;
            return w;
        }
        return target;
    }

    public static object? WidgetAdd(object? target, object? child)
    {
        if (target is SmallSharpWidget w && child is SmallSharpWidget c)
        {
            w.Children.Add(c);
            return w;
        }
        return target;
    }

    public static object? WidgetSetChild(object? target, int index, object? child)
    {
        if (target is SmallSharpWidget w && child is SmallSharpWidget c)
        {
            while (w.Children.Count <= index)
                w.Children.Add(new SmallSharpWidget(""));
            w.Children[index] = c;
            return w;
        }
        return target;
    }

    public static Dictionary<string, object?> Dict(params (object? Key, object? Value)[] pairs)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (k, v) in pairs)
            result[KeyString(k)] = v;
        return result;
    }

    public static string KeyString(object? key) => key switch
    {
        SmallSharpSymbol sym => sym.Name,
        string s => s,
        _ => AsString(key)
    };

    public static object? At(object? collection, object? key)
    {
        if (collection is IDictionary<string, object?> sdict)
            return sdict.TryGetValue(KeyString(key), out var val) ? val : null;
        if (collection is System.Collections.IDictionary dict)
        {
            var k = KeyString(key);
            return dict.Contains(k) ? dict[k] : null;
        }
        if (collection is IList<object?> list)
        {
            var idx = Int(key) - 1;
            if (idx >= 0 && idx < list.Count) return list[idx];
        }
        return null;
    }

    public static Dictionary<string, object?> AtPutImmutable(object? collection, object? key, object? value)
    {
        var copy = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (collection is IDictionary<string, object?> sdict)
        {
            foreach (var kv in sdict)
                copy[kv.Key] = kv.Value;
        }
        else if (collection is System.Collections.IDictionary dict)
        {
            foreach (System.Collections.DictionaryEntry entry in dict)
                copy[KeyString(entry.Key)] = entry.Value;
        }
        copy[KeyString(key)] = value;
        return copy;
    }

    public static List<object?> AddImmutable(object? collection, object? item)
    {
        var copy = collection is IEnumerable<object?> seq ? new List<object?>(seq) : new List<object?>();
        copy.Add(item);
        return copy;
    }

    public static List<object?> RemoveAtImmutable(object? collection, object? index)
    {
        var copy = collection is IEnumerable<object?> seq ? new List<object?>(seq) : new List<object?>();
        var idx = Int(index) - 1;
        if (idx >= 0 && idx < copy.Count) copy.RemoveAt(idx);
        return copy;
    }

    public static int Size(object? collection) => collection switch
    {
        ICollection<object?> list => list.Count,
        IDictionary<string, object?> dict => dict.Count,
        System.Collections.ICollection col => col.Count,
        string s => s.Length,
        _ => 0
    };

    public static int Int(object? value) => value switch
    {
        int i => i,
        long l => (int)l,
        double d => (int)d,
        float f => (int)f,
        decimal m => (int)m,
        string s when int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => 0
    };

    public static double Double(object? value) => value switch
    {
        double d => d,
        float f => f,
        int i => i,
        long l => l,
        decimal m => (double)m,
        string s when double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => 0.0
    };

    public static bool Bool(object? value) => value is true;

    public static string AsString(object? value) => value switch
    {
        null => "nil",
        string s => s,
        SmallSharpSymbol sym => sym.ToString(),
        int i => i.ToString(System.Globalization.CultureInfo.InvariantCulture),
        long l => l.ToString(System.Globalization.CultureInfo.InvariantCulture),
        double d => d.ToString(System.Globalization.CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        _ => value.ToString() ?? ""
    };

    public static string FormatValue(object? value) => value switch
    {
        null => "nil",
        string s => $"'{s}'",
        SmallSharpSymbol sym => sym.ToString(),
        bool b => b ? "true" : "false",
        IDictionary<string, object?> dict => "#{ " + string.Join(". ", dict.Select(kv => $"#{kv.Key} -> {FormatValue(kv.Value)}")) + " }",
        IList<object?> list => "#( " + string.Join(" ", list.Select(FormatValue)) + " )",
        _ => AsString(value)
    };

    public static string Concat(object? lhs, object? rhs) => AsString(lhs) + AsString(rhs);

    public static object Add(object? lhs, object? rhs)
    {
        if (lhs is int a && rhs is int b) return a + b;
        return Double(lhs) + Double(rhs);
    }

    public static object Sub(object? lhs, object? rhs)
    {
        if (lhs is int a && rhs is int b) return a - b;
        return Double(lhs) - Double(rhs);
    }

    public static object Mul(object? lhs, object? rhs)
    {
        if (lhs is int a && rhs is int b) return a * b;
        return Double(lhs) * Double(rhs);
    }

    public static object Div(object? lhs, object? rhs)
    {
        var r = Double(rhs);
        if (r == 0.0) return 0.0;
        return Double(lhs) / r;
    }

    public static bool Eq(object? lhs, object? rhs)
    {
        if (lhs is null && rhs is null) return true;
        if (lhs is null || rhs is null) return false;
        if (ReferenceEquals(lhs, rhs)) return true;
        if (lhs is SmallSharpOption oa && rhs is SmallSharpOption ob)
            return oa.IsSome == ob.IsSome && (!oa.IsSome || Eq(oa.Value, ob.Value));
        if (lhs is SmallSharpResult ra && rhs is SmallSharpResult rb)
            return ra.IsOk == rb.IsOk && (ra.IsOk ? Eq(ra.Value, rb.Value) : Eq(ra.Error, rb.Error));
        if (lhs is SmallSharpSymbol sa && rhs is SmallSharpSymbol sb) return sa == sb;
        if (lhs is string a && rhs is string b) return string.Equals(a, b, StringComparison.Ordinal);
        if (lhs is int ia && rhs is int ib) return ia == ib;
        if (lhs is double da && rhs is double db) return da == db;
        if (lhs is (int or long or double or float or decimal) && rhs is (int or long or double or float or decimal))
            return Double(lhs) == Double(rhs);
        if (lhs is bool ba && rhs is bool bb) return ba == bb;
        return string.Equals(AsString(lhs), AsString(rhs), StringComparison.Ordinal);
    }

    public static bool Lt(object? lhs, object? rhs) => Double(lhs) < Double(rhs);
    public static bool Gt(object? lhs, object? rhs) => Double(lhs) > Double(rhs);
    public static bool Le(object? lhs, object? rhs) => Double(lhs) <= Double(rhs);
    public static bool Ge(object? lhs, object? rhs) => Double(lhs) >= Double(rhs);

    public static object? CallBlock(object? block) => block switch
    {
        SmallSharpOption opt => opt.IsSome ? opt.Value : null,
        SmallSharpResult res => res.IsOk ? res.Value : null,
        Func<object?> fn0 => fn0(),
        Func<object?, object?> fn1 => fn1(null),
        Action act0 => InvokeAction(act0),
        _ => block
    };

    public static object? CallBlock(object? block, object? arg) => block switch
    {
        Func<object?, object?> fn1 => fn1(arg),
        Func<object?> fn0 => fn0(),
        Action<object?> act1 => InvokeAction(() => act1(arg)),
        _ => block
    };

    public static object? CallBlock(object? block, object? arg1, object? arg2) => block switch
    {
        Func<object?, object?, object?> fn2 => fn2(arg1, arg2),
        Func<object?, object?> fn1 => fn1(arg1),
        Func<object?> fn0 => fn0(),
        _ => block
    };

    private static object? InvokeAction(Action action)
    {
        action();
        return null;
    }

    public static object? Match(object? subject, params (object? Pattern, object? Branch)[] cases)
    {
        if (subject is SmallSharpOption opt)
        {
            var tag = opt.IsSome ? "some" : "none";
            foreach (var (pattern, branch) in cases)
            {
                if (pattern is SmallSharpSymbol sym && sym.Name == tag)
                    return opt.IsSome ? CallBlock(branch, opt.Value) : CallBlock(branch);
            }
        }
        else if (subject is SmallSharpResult res)
        {
            var tag = res.IsOk ? "ok" : "error";
            foreach (var (pattern, branch) in cases)
            {
                if (pattern is SmallSharpSymbol sym && sym.Name == tag)
                    return res.IsOk ? CallBlock(branch, res.Value) : CallBlock(branch, res.Error);
            }
        }
        object? wildcard = null;
        foreach (var (pattern, branch) in cases)
        {
            if (pattern is SmallSharpSymbol sym && sym.Name == "_")
            {
                wildcard = branch;
                continue;
            }
            if (Eq(subject, pattern))
                return CallBlock(branch, subject);
        }
        return wildcard is not null ? CallBlock(wildcard, subject) : null;
    }

    public static SmallSharpOption CoerceOption(object? val) => val switch
    {
        SmallSharpOption o => o,
        null => SmallSharpOption.None,
        _ => SmallSharpOption.Some(val)
    };

    public static SmallSharpResult CoerceResult(object? val) => val switch
    {
        SmallSharpResult r => r,
        _ => SmallSharpResult.Ok(val)
    };

    public static List<object?> CoerceList(object? val) => val switch
    {
        List<object?> list => new List<object?>(list),
        IEnumerable<object?> seq when val is not string => seq.ToList(),
        null => new List<object?>(),
        _ => new List<object?> { val }
    };

    public static object? MonadBind(object? builder, object? m, object? fn)
        => builder is ComputationBuilder b ? b.BindDo(m, fn) : CallBlock(fn, m);
    public static object? MonadReturn(object? builder, object? value)
        => builder is ComputationBuilder b ? b.Return(value) : value;
    public static object? MonadReturnFrom(object? builder, object? m)
        => builder is ComputationBuilder b ? b.ReturnFrom(m) : m;
    public static object? MonadZero(object? builder)
        => builder is ComputationBuilder b ? b.Zero() : null;
    public static object? MonadYield(object? builder, object? value)
        => builder is ComputationBuilder b ? b.Yield(value) : value;
    public static object? MonadYieldFrom(object? builder, object? m)
        => builder is ComputationBuilder b ? b.YieldFrom(m) : m;
    public static object? MonadCombine(object? builder, object? first, object? secondBlock)
        => builder is ComputationBuilder b ? b.CombineWith(first, secondBlock) : CallBlock(secondBlock);
    public static object? MonadFor(object? builder, object? collection, object? bodyBlock)
        => builder is ComputationBuilder b ? b.ForDo(collection, bodyBlock) : null;
    public static object? MonadMerge(object? builder, object? first, object? second, object? fn)
        => builder is ComputationBuilder b ? b.MergeWithDo(first, second, fn) : CallBlock(fn, first, second);

    public static bool IsSome(object? x) => x is SmallSharpOption o && o.IsSome;
    public static bool IsNone(object? x) => x is SmallSharpOption o ? !o.IsSome : x is null;
    public static bool IsOk(object? x) => x is SmallSharpResult r && r.IsOk;
    public static bool IsError(object? x) => x is SmallSharpResult r && !r.IsOk;
    public static object? ErrorValue(object? x) => x is SmallSharpResult r ? r.Error : null;

    public static object? DefaultValue(object? x, object? fallback) => x switch
    {
        SmallSharpOption o => o.IsSome ? o.Value : fallback,
        SmallSharpResult r => r.IsOk ? r.Value : fallback,
        _ => x ?? fallback
    };

    public static object? DefaultWith(object? x, object? fn) => x switch
    {
        SmallSharpOption o => o.IsSome ? o.Value : CallBlock(fn),
        SmallSharpResult r => r.IsOk ? r.Value : CallBlock(fn, r.Error),
        _ => x ?? CallBlock(fn)
    };

    public static object? Map(object? x, object? fn) => x switch
    {
        SmallSharpOption o => o.IsSome ? SmallSharpOption.Some(CallBlock(fn, o.Value)) : SmallSharpOption.None,
        SmallSharpResult r => r.IsOk ? SmallSharpResult.Ok(CallBlock(fn, r.Value)) : r,
        IEnumerable<object?> seq when x is not string => seq.Select(item => CallBlock(fn, item)).ToList(),
        _ => x
    };

    public static object? MapError(object? x, object? fn)
        => x is SmallSharpResult r && !r.IsOk ? SmallSharpResult.Fail(CallBlock(fn, r.Error)) : x;

    public static object? Bind(object? x, object? fn) => x switch
    {
        SmallSharpOption o => o.IsSome ? CoerceOption(CallBlock(fn, o.Value)) : SmallSharpOption.None,
        SmallSharpResult r => r.IsOk ? CoerceResult(CallBlock(fn, r.Value)) : r,
        IEnumerable<object?> seq when x is not string => FlatMap(seq, fn),
        _ => x
    };

    public static object? Filter(object? x, object? fn) => x switch
    {
        SmallSharpOption o => o.IsSome && Bool(CallBlock(fn, o.Value)) ? o : SmallSharpOption.None,
        IEnumerable<object?> seq when x is not string => seq.Where(item => Bool(CallBlock(fn, item))).ToList(),
        _ => x
    };

    public static object? MatchSomeNone(object? x, object? someFn, object? noneFn)
    {
        var o = CoerceOption(x);
        return o.IsSome ? CallBlock(someFn, o.Value) : CallBlock(noneFn);
    }

    public static object? MatchOkError(object? x, object? okFn, object? errFn)
    {
        var r = CoerceResult(x);
        return r.IsOk ? CallBlock(okFn, r.Value) : CallBlock(errFn, r.Error);
    }

    public static List<object?> Collect(object? x, object? fn)
        => CoerceList(x).Select(item => CallBlock(fn, item)).ToList();

    public static List<object?> Select(object? x, object? fn)
        => CoerceList(x).Where(item => Bool(CallBlock(fn, item))).ToList();

    public static List<object?> FlatMap(object? x, object? fn)
    {
        var acc = new List<object?>();
        foreach (var item in CoerceList(x))
        {
            var mapped = CallBlock(fn, item);
            if (mapped is IEnumerable<object?> seq && mapped is not string) acc.AddRange(seq);
            else if (mapped is not null) acc.Add(mapped);
        }
        return acc;
    }

    public static List<object?> ListConcat(object? first, object? second)
    {
        var acc = CoerceList(first);
        if (second is IEnumerable<object?> seq && second is not string) acc.AddRange(seq);
        else if (second is not null) acc.Add(second);
        return acc;
    }

    public static SmallSharpTransition WithCmd(object? model, object? cmd)
        => new(model, cmd as SmallSharpCmd ?? SmallSharpCmd.None);

    public static object? TaskThen(object? task, object? fn)
        => task is SmallSharpTask t ? t.Then(fn) : SmallSharpTask.Resolved(task).Then(fn);

    public static object? TaskCatch(object? task, object? fn)
        => task is SmallSharpTask t ? t.Catch(fn) : SmallSharpTask.Resolved(task);

    public static object? TaskFinally(object? task, object? fn)
        => task is SmallSharpTask t ? t.Finally(fn) : SmallSharpTask.Resolved(task).Finally(fn);

    public static object? TaskCancel(object? task)
    {
        if (task is SmallSharpTask t) t.Cancel();
        return task;
    }

    public static object? TaskAwait(object? task)
        => task is SmallSharpTask t ? t.Await() : task;

    public static SmallSharpCmd TaskToCmd(object? task, object? key, object? onSuccess, object? onError)
    {
        var t = task as SmallSharpTask ?? SmallSharpTask.Resolved(task);
        var keyStr = key is null ? null : KeyString(key);
        return SmallSharpCmd.FromTask(t, keyStr, onSuccess, onError);
    }
}

public sealed class SmallSharpTaskException : Exception
{
    public object? ErrorValue { get; }
    public SmallSharpTaskException(object? errorValue)
        : base(errorValue is null ? "Task failed" : SmallSharpRuntime.AsString(errorValue))
        => ErrorValue = errorValue;
}

public sealed class SmallSharpTask
{
    public Task<object?> InnerTask { get; }
    public CancellationTokenSource Cts { get; }

    internal SmallSharpTask(Task<object?> innerTask, CancellationTokenSource cts)
    {
        InnerTask = innerTask;
        Cts = cts;
    }

    public static SmallSharpTask Resolved(object? value)
        => new(Task.FromResult(value), new CancellationTokenSource());

    public static SmallSharpTask Rejected(object? error)
        => new(Task.FromException<object?>(new SmallSharpTaskException(error)), new CancellationTokenSource());

    public static SmallSharpTask Delay(object? ms)
    {
        var cts = new CancellationTokenSource();
        var delayMs = Math.Max(0, SmallSharpRuntime.Int(ms));
        return new SmallSharpTask(RunDelayAsync(delayMs, cts.Token), cts);
    }

    private static async Task<object?> RunDelayAsync(int delayMs, CancellationToken ct)
    {
        await Task.Delay(delayMs, ct).ConfigureAwait(false);
        return null;
    }

    public static SmallSharpTask Run(object? block)
    {
        var cts = new CancellationTokenSource();
        var ct = cts.Token;
        var task = Task.Run<object?>(() =>
        {
            ct.ThrowIfCancellationRequested();
            return SmallSharpRuntime.CallBlock(block);
        }, ct);
        return new SmallSharpTask(task, cts);
    }

    public static SmallSharpTask All(object? items)
    {
        var cts = new CancellationTokenSource();
        var list = SmallSharpRuntime.CoerceList(items);
        var tasks = list.Select(it => it is SmallSharpTask t ? t.InnerTask : Task.FromResult(it)).ToArray();
        return new SmallSharpTask(RunAllAsync(tasks, cts.Token), cts);
    }

    private static async Task<object?> RunAllAsync(Task<object?>[] tasks, CancellationToken ct)
    {
        var results = await Task.WhenAll(tasks).WaitAsync(ct).ConfigureAwait(false);
        return results.ToList<object?>();
    }

    public SmallSharpTask Then(object? block)
    {
        var childCts = CancellationTokenSource.CreateLinkedTokenSource(Cts.Token);
        return new SmallSharpTask(RunThenAsync(InnerTask, block, childCts.Token), childCts);
    }

    private static async Task<object?> RunThenAsync(Task<object?> antecedent, object? block, CancellationToken ct)
    {
        var val = await antecedent.WaitAsync(ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        var next = SmallSharpRuntime.CallBlock(block, val);
        if (next is SmallSharpTask nested)
            return await nested.InnerTask.WaitAsync(ct).ConfigureAwait(false);
        return next;
    }

    public SmallSharpTask Catch(object? errorBlock)
    {
        var childCts = CancellationTokenSource.CreateLinkedTokenSource(Cts.Token);
        return new SmallSharpTask(RunCatchAsync(InnerTask, errorBlock, childCts.Token), childCts);
    }

    private static async Task<object?> RunCatchAsync(Task<object?> antecedent, object? errorBlock, CancellationToken ct)
    {
        try
        {
            return await antecedent.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            ct.ThrowIfCancellationRequested();
            var next = SmallSharpRuntime.CallBlock(errorBlock, UnwrapError(ex));
            if (next is SmallSharpTask nested)
                return await nested.InnerTask.WaitAsync(ct).ConfigureAwait(false);
            return next;
        }
    }

    public SmallSharpTask Finally(object? cleanupBlock)
    {
        var childCts = CancellationTokenSource.CreateLinkedTokenSource(Cts.Token);
        return new SmallSharpTask(RunFinallyAsync(InnerTask, cleanupBlock, childCts.Token), childCts);
    }

    private static async Task<object?> RunFinallyAsync(Task<object?> antecedent, object? cleanupBlock, CancellationToken ct)
    {
        try
        {
            return await antecedent.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _ = SmallSharpRuntime.CallBlock(cleanupBlock);
        }
    }

    public void Cancel()
    {
        try { Cts.Cancel(); } catch (ObjectDisposedException) { }
    }

    public object? Await()
    {
        try { return InnerTask.GetAwaiter().GetResult(); }
        catch (SmallSharpTaskException ex) { throw new InvalidOperationException(ex.Message, ex); }
    }

    public static object? UnwrapError(Exception ex)
    {
        var cur = ex is AggregateException agg && agg.InnerExceptions.Count == 1 ? agg.InnerExceptions[0] : ex;
        return cur is SmallSharpTaskException ste ? (ste.ErrorValue ?? ste.Message) : cur.Message;
    }

    public override string ToString() => InnerTask.Status switch
    {
        TaskStatus.RanToCompletion => "a Task(resolved)",
        TaskStatus.Faulted => "a Task(rejected)",
        TaskStatus.Canceled => "a Task(cancelled)",
        _ => "a Task(pending)"
    };
}

public static class SmallSharpHttp
{
    private static readonly HttpClient SharedClient = new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    public static SmallSharpTask Get(object? urlObj)
    {
        var url = SmallSharpRuntime.AsString(urlObj);
        var cts = new CancellationTokenSource();
        return new SmallSharpTask(RunGetAsync(url, cts.Token), cts);
    }

    private static async Task<object?> RunGetAsync(string url, CancellationToken ct)
    {
        using var resp = await SharedClient.GetAsync(url, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new SmallSharpTaskException($"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase} ({url})");
        return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }
}

public enum SmallSharpCmdKind { None, OfMsg, Delay, Batch, Cancel, RunTask, RunBlock, Animate }

public sealed class SmallSharpCmd
{
    public static readonly SmallSharpCmd None = new(SmallSharpCmdKind.None);

    public SmallSharpCmdKind Kind { get; }
    public object? Message { get; }
    public int DelayMs { get; }
    public string? Key { get; }
    public IReadOnlyList<SmallSharpCmd> Commands { get; }
    public SmallSharpTask? Task { get; }
    public object? WorkBlock { get; }
    public object? OnSuccess { get; }
    public object? OnError { get; }

    private SmallSharpCmd(
        SmallSharpCmdKind kind,
        object? message = null,
        int delayMs = 0,
        string? key = null,
        IReadOnlyList<SmallSharpCmd>? commands = null,
        SmallSharpTask? task = null,
        object? workBlock = null,
        object? onSuccess = null,
        object? onError = null)
    {
        Kind = kind;
        Message = message;
        DelayMs = delayMs;
        Key = key;
        Commands = commands ?? Array.Empty<SmallSharpCmd>();
        Task = task;
        WorkBlock = workBlock;
        OnSuccess = onSuccess;
        OnError = onError;
    }

    public static SmallSharpCmd OfMsg(object? msg) => new(SmallSharpCmdKind.OfMsg, message: msg);

    public static SmallSharpCmd Delay(object? ms, object? msg, object? key = null)
        => new(SmallSharpCmdKind.Delay, message: msg, delayMs: Math.Max(0, SmallSharpRuntime.Int(ms)), key: key is null ? null : SmallSharpRuntime.KeyString(key));

    public static SmallSharpCmd Batch(object? items)
    {
        var list = SmallSharpRuntime.CoerceList(items).OfType<SmallSharpCmd>().Where(c => c.Kind != SmallSharpCmdKind.None).ToList();
        return list.Count == 0 ? None : new SmallSharpCmd(SmallSharpCmdKind.Batch, commands: list);
    }

    public static SmallSharpCmd Cancel(object? key)
        => new(SmallSharpCmdKind.Cancel, key: SmallSharpRuntime.KeyString(key));

    /// <summary>Host chrome animation by key (Live Avalonia); no-op on hosts without AnimateKeyHandler.</summary>
    public static SmallSharpCmd Animate(object? animationKey)
        => new(SmallSharpCmdKind.Animate, key: SmallSharpRuntime.KeyString(animationKey));

    public static SmallSharpCmd FromTask(SmallSharpTask task, string? key, object? onSuccess, object? onError)
        => new(SmallSharpCmdKind.RunTask, key: key, task: task, onSuccess: onSuccess, onError: onError);

    public static SmallSharpCmd Run(object? workBlock, object? onSuccess, object? onError, object? key = null)
        => new(SmallSharpCmdKind.RunBlock, key: key is null ? null : SmallSharpRuntime.KeyString(key), workBlock: workBlock, onSuccess: onSuccess, onError: onError);

    public override string ToString() => Kind switch
    {
        SmallSharpCmdKind.None => "Cmd none",
        SmallSharpCmdKind.OfMsg => $"Cmd ofMsg: {SmallSharpRuntime.FormatValue(Message)}",
        SmallSharpCmdKind.Delay => $"Cmd delay: {DelayMs}",
        SmallSharpCmdKind.Batch => $"Cmd batch: ({Commands.Count})",
        SmallSharpCmdKind.Cancel => $"Cmd cancel: #{Key}",
        SmallSharpCmdKind.RunTask => Key is null ? "Cmd task" : $"Cmd task(#{Key})",
        SmallSharpCmdKind.RunBlock => Key is null ? "Cmd run" : $"Cmd run(#{Key})",
        SmallSharpCmdKind.Animate => $"Cmd animate: #{Key}",
        _ => "Cmd"
    };
}

public enum SmallSharpSubKind { None, Batch, Every }

public sealed class SmallSharpSub
{
    public static readonly SmallSharpSub None = new(SmallSharpSubKind.None);

    public SmallSharpSubKind Kind { get; }
    public string Key { get; }
    public int IntervalMs { get; }
    public object? Message { get; }
    public IReadOnlyList<SmallSharpSub> Subscriptions { get; }

    private SmallSharpSub(
        SmallSharpSubKind kind,
        string key = "",
        int intervalMs = 0,
        object? message = null,
        IReadOnlyList<SmallSharpSub>? subscriptions = null)
    {
        Kind = kind;
        Key = key;
        IntervalMs = intervalMs;
        Message = message;
        Subscriptions = subscriptions ?? Array.Empty<SmallSharpSub>();
    }

    public static SmallSharpSub Every(object? key, object? ms, object? msg)
    {
        var k = SmallSharpRuntime.KeyString(key);
        if (string.IsNullOrWhiteSpace(k)) k = "__sub_every";
        return new SmallSharpSub(SmallSharpSubKind.Every, key: k, intervalMs: Math.Max(10, SmallSharpRuntime.Int(ms)), message: msg);
    }

    public static SmallSharpSub Batch(object? items)
    {
        var list = SmallSharpRuntime.CoerceList(items).OfType<SmallSharpSub>().Where(s => s.Kind != SmallSharpSubKind.None).ToList();
        return list.Count == 0 ? None : new SmallSharpSub(SmallSharpSubKind.Batch, subscriptions: list);
    }

    public Dictionary<string, SmallSharpSub> FlattenByKey()
    {
        var acc = new Dictionary<string, SmallSharpSub>(StringComparer.Ordinal);
        Collect(this, acc);
        return acc;
    }

    private static void Collect(SmallSharpSub sub, Dictionary<string, SmallSharpSub> acc)
    {
        switch (sub.Kind)
        {
            case SmallSharpSubKind.Every:
                acc[sub.Key] = sub;
                break;
            case SmallSharpSubKind.Batch:
                foreach (var child in sub.Subscriptions)
                    Collect(child, acc);
                break;
        }
    }

    public override string ToString() => Kind switch
    {
        SmallSharpSubKind.None => "Sub none",
        SmallSharpSubKind.Batch => $"Sub batch: ({Subscriptions.Count})",
        SmallSharpSubKind.Every => $"Sub key: #{Key} every: {IntervalMs} dispatch: {SmallSharpRuntime.FormatValue(Message)}",
        _ => "Sub"
    };
}

public sealed record SmallSharpTransition(object? Model, SmallSharpCmd Cmd)
{
    public static (object? Model, SmallSharpCmd Cmd) Unwrap(object? value)
        => value is SmallSharpTransition t ? (t.Model, t.Cmd) : (value, SmallSharpCmd.None);
}

public sealed class SmallSharpCmdRunner : IDisposable
{
    private sealed record ActiveSubEntry(int IntervalMs, string MessageSignature, CancellationTokenSource Cts);

    private readonly Action<object?> _dispatch;
    private readonly CancellationTokenSource _lifetimeCts = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _active = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ActiveSubEntry> _activeSubs = new(StringComparer.Ordinal);
    private readonly object _subLock = new();
    private int _inFlight;
    private volatile bool _disposed;

    public SmallSharpCmdRunner(Action<object?> dispatch) => _dispatch = dispatch;

    /// <summary>Optional host hook for <see cref="SmallSharpCmdKind.Animate"/> (Live Avalonia / desktop chrome).</summary>
    public Action<string>? AnimateKeyHandler { get; set; }

    public int InFlightCount => Volatile.Read(ref _inFlight);

    public int ActiveSubscriptionCount
    {
        get
        {
            lock (_subLock)
                return _activeSubs.Count;
        }
    }

    public event Action? StateChanged;

    public void Execute(SmallSharpCmd cmd)
    {
        if (_disposed || cmd.Kind == SmallSharpCmdKind.None) return;

        switch (cmd.Kind)
        {
            case SmallSharpCmdKind.OfMsg:
                _dispatch(cmd.Message);
                break;

            case SmallSharpCmdKind.Batch:
                foreach (var child in cmd.Commands)
                    Execute(child);
                break;

            case SmallSharpCmdKind.Animate:
                // Desktop/native hosts may wire AnimateKeyHandler; default is a safe no-op.
                if (!string.IsNullOrEmpty(cmd.Key))
                    AnimateKeyHandler?.Invoke(cmd.Key);
                break;

            case SmallSharpCmdKind.Cancel:
                if (!string.IsNullOrEmpty(cmd.Key) && _active.TryRemove(cmd.Key, out var existing))
                {
                    try { existing.Cancel(); } catch (ObjectDisposedException) { }
                    try { existing.Dispose(); } catch (ObjectDisposedException) { }
                    StateChanged?.Invoke();
                }
                break;

            case SmallSharpCmdKind.Delay:
            {
                var cts = Register(cmd.Key, out var trackKey);
                var ct = cts.Token;
                Interlocked.Increment(ref _inFlight);
                StateChanged?.Invoke();
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(cmd.DelayMs, ct).ConfigureAwait(false);
                        if (!ct.IsCancellationRequested && !_disposed)
                            _dispatch(cmd.Message);
                    }
                    catch (OperationCanceledException) { }
                    finally
                    {
                        Interlocked.Decrement(ref _inFlight);
                        Release(trackKey, cts);
                    }
                }, ct);
                break;
            }

            case SmallSharpCmdKind.RunBlock when cmd.WorkBlock is not null:
            {
                var cts = Register(cmd.Key, out var trackKey);
                var ct = cts.Token;
                Interlocked.Increment(ref _inFlight);
                StateChanged?.Invoke();
                _ = Task.Run(() =>
                {
                    try
                    {
                        ct.ThrowIfCancellationRequested();
                        var val = SmallSharpRuntime.CallBlock(cmd.WorkBlock);
                        if (!ct.IsCancellationRequested && !_disposed && cmd.OnSuccess is not null)
                        {
                            var msg = SmallSharpRuntime.CallBlock(cmd.OnSuccess, val);
                            if (!ct.IsCancellationRequested && !_disposed && msg is not null)
                                _dispatch(msg);
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex)
                    {
                        if (!ct.IsCancellationRequested && !_disposed && cmd.OnError is not null)
                        {
                            var msg = SmallSharpRuntime.CallBlock(cmd.OnError, SmallSharpTask.UnwrapError(ex));
                            if (!ct.IsCancellationRequested && !_disposed && msg is not null)
                                _dispatch(msg);
                        }
                    }
                    finally
                    {
                        Interlocked.Decrement(ref _inFlight);
                        Release(trackKey, cts);
                    }
                });
                break;
            }

            case SmallSharpCmdKind.RunTask when cmd.Task is not null:
            {
                var task = cmd.Task;
                var cts = Register(cmd.Key, out var trackKey);
                var ct = cts.Token;
                var reg = ct.Register(() => task.Cancel());
                Interlocked.Increment(ref _inFlight);
                StateChanged?.Invoke();
                _ = Task.Run(async () =>
                {
                    try
                    {
                        var val = await task.InnerTask.WaitAsync(ct).ConfigureAwait(false);
                        if (!ct.IsCancellationRequested && !_disposed && cmd.OnSuccess is not null)
                        {
                            var msg = SmallSharpRuntime.CallBlock(cmd.OnSuccess, val);
                            if (!ct.IsCancellationRequested && !_disposed && msg is not null)
                                _dispatch(msg);
                        }
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex)
                    {
                        if (!ct.IsCancellationRequested && !_disposed && cmd.OnError is not null)
                        {
                            var msg = SmallSharpRuntime.CallBlock(cmd.OnError, SmallSharpTask.UnwrapError(ex));
                            if (!ct.IsCancellationRequested && !_disposed && msg is not null)
                                _dispatch(msg);
                        }
                    }
                    finally
                    {
                        reg.Dispose();
                        Interlocked.Decrement(ref _inFlight);
                        Release(trackKey, cts);
                    }
                });
                break;
            }
        }
    }

    public void ReconcileSubscriptions(object? rawSub)
    {
        if (_disposed) return;

        var sub = rawSub as SmallSharpSub ?? SmallSharpSub.None;
        var desired = sub.FlattenByKey();
        bool changed = false;

        lock (_subLock)
        {
            if (_disposed) return;

            var toRemove = _activeSubs.Keys.Where(k => !desired.ContainsKey(k)).ToList();
            foreach (var key in toRemove)
            {
                if (_activeSubs.Remove(key, out var removed))
                {
                    try { removed.Cts.Cancel(); } catch (ObjectDisposedException) { }
                    try { removed.Cts.Dispose(); } catch (ObjectDisposedException) { }
                    changed = true;
                }
            }

            foreach (var (key, spec) in desired)
            {
                var sig = SmallSharpRuntime.FormatValue(spec.Message);
                if (_activeSubs.TryGetValue(key, out var existing))
                {
                    if (existing.IntervalMs == spec.IntervalMs && string.Equals(existing.MessageSignature, sig, StringComparison.Ordinal))
                        continue;

                    try { existing.Cts.Cancel(); } catch (ObjectDisposedException) { }
                    try { existing.Cts.Dispose(); } catch (ObjectDisposedException) { }
                    _activeSubs.Remove(key);
                }

                var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
                _activeSubs[key] = new ActiveSubEntry(spec.IntervalMs, sig, cts);
                StartEverySubscription(spec, cts.Token);
                changed = true;
            }
        }

        if (changed)
            StateChanged?.Invoke();
    }

    private void StartEverySubscription(SmallSharpSub spec, CancellationToken ct)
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
            catch (OperationCanceledException) { }
        }, ct);
    }

    private CancellationTokenSource Register(string? key, out string trackKey)
    {
        trackKey = string.IsNullOrEmpty(key) ? $"__anon_{Guid.NewGuid():N}" : key;
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
        if (!string.IsNullOrEmpty(key) && _active.TryGetValue(key, out var prev))
        {
            try { prev.Cancel(); } catch (ObjectDisposedException) { }
        }
        _active[trackKey] = cts;
        return cts;
    }

    private void Release(string trackKey, CancellationTokenSource cts)
    {
        if (_active.TryGetValue(trackKey, out var cur) && ReferenceEquals(cur, cts))
            _active.TryRemove(trackKey, out _);
        try { cts.Dispose(); } catch (ObjectDisposedException) { }
        StateChanged?.Invoke();
    }

    public void CancelAll()
    {
        foreach (var kv in _active.ToArray())
        {
            if (_active.TryRemove(kv.Key, out var cts))
            {
                try { cts.Cancel(); } catch (ObjectDisposedException) { }
                try { cts.Dispose(); } catch (ObjectDisposedException) { }
            }
        }
        lock (_subLock)
        {
            foreach (var entry in _activeSubs.Values)
            {
                try { entry.Cts.Cancel(); } catch (ObjectDisposedException) { }
                try { entry.Cts.Dispose(); } catch (ObjectDisposedException) { }
            }
            _activeSubs.Clear();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelAll();
        try { _lifetimeCts.Cancel(); } catch (ObjectDisposedException) { }
        try { _lifetimeCts.Dispose(); } catch (ObjectDisposedException) { }
    }
}

public sealed class SmallSharpOption
{
    public bool IsSome { get; }
    public object? Value { get; }
    public static readonly SmallSharpOption None = new(false, null);
    private SmallSharpOption(bool isSome, object? value) { IsSome = isSome; Value = value; }
    public static SmallSharpOption Some(object? value) => new(true, value);
    public static SmallSharpOption OfNullable(object? value) => value is null ? None : Some(value);
    public override string ToString() => IsSome ? $"Some({SmallSharpRuntime.AsString(Value)})" : "None";
}

public sealed class SmallSharpResult
{
    public bool IsOk { get; }
    public object? Value { get; }
    public object? Error { get; }
    private SmallSharpResult(bool isOk, object? value, object? error) { IsOk = isOk; Value = value; Error = error; }
    public static SmallSharpResult Ok(object? value) => new(true, value, null);
    public static SmallSharpResult Fail(object? error) => new(false, null, error);
    public override string ToString() => IsOk ? $"Ok({SmallSharpRuntime.AsString(Value)})" : $"Error({SmallSharpRuntime.AsString(Error)})";
}

public class ComputationBuilder
{
    public virtual object? Yourself() => this;
    public virtual object? BindDo(object? m, object? fn) => SmallSharpRuntime.CallBlock(fn, m);
    public virtual object? Return(object? value) => value;
    public virtual object? ReturnFrom(object? m) => m;
    public virtual object? Zero() => null;
    public virtual object? Yield(object? value) => Return(value);
    public virtual object? YieldFrom(object? m) => ReturnFrom(m);
    public virtual object? CombineWith(object? first, object? secondBlock)
        => BindDo(first, (Func<object?, object?>)(_ => SmallSharpRuntime.CallBlock(secondBlock)));
    public virtual object? ForDo(object? collection, object? bodyBlock)
    {
        object? acc = Zero();
        foreach (var item in SmallSharpRuntime.CoerceList(collection))
        {
            var cur = item;
            acc = CombineWith(acc, (Func<object?>)(() => SmallSharpRuntime.CallBlock(bodyBlock, cur)));
        }
        return acc;
    }
    public virtual object? MergeWithDo(object? first, object? second, object? fn)
        => BindDo(first, (Func<object?, object?>)(a => BindDo(second, (Func<object?, object?>)(b => SmallSharpRuntime.CallBlock(fn, a, b)))));
}

public class OptionBuilder : ComputationBuilder
{
    public static readonly OptionBuilder Shared = new();
    public override object? BindDo(object? m, object? fn)
    {
        var opt = SmallSharpRuntime.CoerceOption(m);
        return opt.IsSome ? SmallSharpRuntime.CallBlock(fn, opt.Value) : SmallSharpOption.None;
    }
    public override object? Return(object? value) => SmallSharpOption.Some(value);
    public override object? ReturnFrom(object? m) => SmallSharpRuntime.CoerceOption(m);
    public override object? Zero() => SmallSharpOption.None;
    public override object? CombineWith(object? first, object? secondBlock)
    {
        var opt = SmallSharpRuntime.CoerceOption(first);
        return opt.IsSome ? opt : SmallSharpRuntime.CallBlock(secondBlock);
    }
    public override object? MergeWithDo(object? first, object? second, object? fn)
    {
        var o1 = SmallSharpRuntime.CoerceOption(first);
        var o2 = SmallSharpRuntime.CoerceOption(second);
        return o1.IsSome && o2.IsSome ? SmallSharpRuntime.CallBlock(fn, o1.Value, o2.Value) : SmallSharpOption.None;
    }
}

public class ResultBuilder : ComputationBuilder
{
    public static readonly ResultBuilder Shared = new();
    public override object? BindDo(object? m, object? fn)
    {
        var res = SmallSharpRuntime.CoerceResult(m);
        return res.IsOk ? SmallSharpRuntime.CallBlock(fn, res.Value) : res;
    }
    public override object? Return(object? value) => SmallSharpResult.Ok(value);
    public override object? ReturnFrom(object? m) => SmallSharpRuntime.CoerceResult(m);
    public override object? Zero() => SmallSharpResult.Ok(null);
    public override object? CombineWith(object? first, object? secondBlock)
        => first is SmallSharpResult r && !r.IsOk ? r : SmallSharpRuntime.CallBlock(secondBlock);
    public override object? MergeWithDo(object? first, object? second, object? fn)
    {
        var r1 = SmallSharpRuntime.CoerceResult(first);
        var r2 = SmallSharpRuntime.CoerceResult(second);
        if (!r1.IsOk) return r1;
        if (!r2.IsOk) return r2;
        return SmallSharpRuntime.CallBlock(fn, r1.Value, r2.Value);
    }
}

public class ListBuilder : ComputationBuilder
{
    public static readonly ListBuilder Shared = new();
    public override object? BindDo(object? m, object? fn) => SmallSharpRuntime.FlatMap(m, fn);
    public override object? Return(object? value) => new List<object?> { value };
    public override object? ReturnFrom(object? m) => SmallSharpRuntime.CoerceList(m);
    public override object? Zero() => new List<object?>();
    public override object? Yield(object? value) => new List<object?> { value };
    public override object? YieldFrom(object? m) => SmallSharpRuntime.CoerceList(m);
    public override object? CombineWith(object? first, object? secondBlock)
        => SmallSharpRuntime.ListConcat(first, SmallSharpRuntime.CallBlock(secondBlock));
    public override object? ForDo(object? collection, object? bodyBlock) => SmallSharpRuntime.FlatMap(collection, bodyBlock);
    public override object? MergeWithDo(object? first, object? second, object? fn)
    {
        var acc = new List<object?>();
        var list2 = SmallSharpRuntime.CoerceList(second);
        foreach (var a in SmallSharpRuntime.CoerceList(first))
        {
            foreach (var b in list2)
            {
                var mapped = SmallSharpRuntime.CallBlock(fn, a, b);
                if (mapped is IEnumerable<object?> seq && mapped is not string) acc.AddRange(seq);
                else if (mapped is not null) acc.Add(mapped);
            }
        }
        return acc;
    }
}

public class OfflineSyncEngine
{
    public string EndpointUrl { get; }
    public OfflineSyncEngine(string endpointUrl = "https://api.example.com") => EndpointUrl = endpointUrl;

    public string EnqueueRecord(object? entityId, object? payloadJson)
        => $"QUEUED[{SmallSharpRuntime.AsString(entityId)}] -> {EndpointUrl} ({SmallSharpRuntime.AsString(payloadJson)})";
}

public static class SmallSharpFlyoutBindings
{
    public const double CompactPaneLength = 0;
    public const int FlyoutSlot = 0;
    public const int DetailSlot = 1;

    public static string Describe(SmallSharpWidget node)
    {
        var paneWidth = node.DoubleProp("paneWidth", 250);
        var isOpen = node.BoolProp("isOpen");
        var hasPane = node.Children.Count > FlyoutSlot && node.Children[FlyoutSlot].Kind.Length > 0;
        var hasDetail = node.Children.Count > DetailSlot && node.Children[DetailSlot].Kind.Length > 0;
        return "Avalonia.Controls.SplitView"
            + " OpenPaneLength=" + paneWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " CompactPaneLength=" + CompactPaneLength.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + " IsPaneOpen=" + isOpen
            + " DisplayMode=" + (isOpen ? "Inline|Overlay" : "detail")
            + " Pane=" + (hasPane ? "Children[0]" : "empty")
            + " Content=" + (hasDetail ? "Children[1]" : "empty");
    }
}

public static class PricingEngineExports
{
    public static double CalculateTax(double amount, double taxRate)
        => Math.Round(amount * (1.0 + taxRate), 2);
}

public static class DotNetVault
{
    public static string SealSecret(string plainText, string keySeed)
        => Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(plainText + keySeed)));
}

public static class LocalSyncQueue
{
    public static string Enqueue(object? entityId, object? payloadJson)
        => $"QUEUED[{SmallSharpRuntime.AsString(entityId)}] -> local ({SmallSharpRuntime.AsString(payloadJson)})";
}
public partial class CounterApp : SmallSharpMVUApp
{

    public override object? Init()
    {
        return SmallSharpRuntime.Dict((new SmallSharpSymbol("count"), 0), (new SmallSharpSymbol("step"), 1));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? count = null;
        object? step = null;
        count = SmallSharpRuntime.At(model, new SmallSharpSymbol("count"));
        step = SmallSharpRuntime.At(model, new SmallSharpSymbol("step"));
        if (SmallSharpRuntime.Bool(SmallSharpRuntime.Eq(msg, new SmallSharpSymbol("increment"))))
        {
            return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("count"), SmallSharpRuntime.Add(count, step));
        }
        if (SmallSharpRuntime.Bool(SmallSharpRuntime.Eq(msg, new SmallSharpSymbol("decrement"))))
        {
            return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("count"), SmallSharpRuntime.Sub(count, step));
        }
        return model;
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new SmallSharpWidget("VerticalStack"); _ = SmallSharpRuntime.WidgetProp(_r1, "text", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("count")))); _ = SmallSharpRuntime.WidgetProp(_r1, "spacing", 16); _ = SmallSharpRuntime.WidgetProp(_r1, "padding", 24); _ = SmallSharpRuntime.WidgetProp(_r1, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("decrement")); })); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r2, "text", SmallSharpRuntime.Concat("Count: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("count"))))); _ = SmallSharpRuntime.WidgetProp(_r2, "fontSize", 28); _ = SmallSharpRuntime.WidgetFlag(_r2, "bold"); return _r2; }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new SmallSharpWidget("HorizontalStack"); _ = SmallSharpRuntime.WidgetProp(_r3, "spacing", 20); _ = SmallSharpRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r4 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r4, "text", "-"); _ = SmallSharpRuntime.WidgetProp(_r4, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("decrement")); })); return _r4; }))()); _ = SmallSharpRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r5 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r5, "text", "+"); _ = SmallSharpRuntime.WidgetProp(_r5, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("increment")); })); return _r5; }))()); return _r3; }))()); return _r1; }))();
    }
}

public partial class TodoApp : SmallSharpMVUApp
{

    public override object? Init()
    {
        return SmallSharpRuntime.Dict((new SmallSharpSymbol("items"), new List<object?> { "Design SmallSharp AST", "Extract Native Project", "Ship Zero-Bridge App" }));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? items = null;
        items = SmallSharpRuntime.At(model, new SmallSharpSymbol("items"));
        return SmallSharpRuntime.Match(msg, (new SmallSharpSymbol("addSample"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("items"), SmallSharpRuntime.AddImmutable(items, "New Task Item")); })), (new SmallSharpSymbol("removeLast"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("items"), SmallSharpRuntime.RemoveAtImmutable(items, SmallSharpRuntime.Size(items))); })), (new SmallSharpSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new SmallSharpWidget("VerticalStack"); _ = SmallSharpRuntime.WidgetProp(_r1, "spacing", 14); _ = SmallSharpRuntime.WidgetProp(_r1, "padding", 20); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r2, "text", "SmallSharp Todo List"); _ = SmallSharpRuntime.WidgetProp(_r2, "fontSize", 24); return SmallSharpRuntime.WidgetFlag(_r2, "bold"); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new SmallSharpWidget("HorizontalStack"); _ = SmallSharpRuntime.WidgetProp(_r3, "spacing", 10); _ = SmallSharpRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r4 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r4, "text", "+ Add Task"); return SmallSharpRuntime.WidgetProp(_r4, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("addSample")); })); }))()); _ = SmallSharpRuntime.WidgetAdd(_r3, ((Func<object?>)(() => { object? _r5 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r5, "text", "Remove Last"); return SmallSharpRuntime.WidgetProp(_r5, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("removeLast")); })); }))()); return _r3; }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r6 = new SmallSharpWidget("ListView"); _ = SmallSharpRuntime.WidgetProp(_r6, "items", SmallSharpRuntime.At(model, new SmallSharpSymbol("items"))); return SmallSharpRuntime.WidgetProp(_r6, "spacing", 8); }))()); return _r1; }))();
    }
}

public partial class CheckoutService : SmallSharpObject
{
    public object? lastTotal;
    public object? lastSyncReceipt;

    public virtual object? ProcessOrderAmountTaxRateUserId(object? amount, object? rate, object? uid)
    {
        object? total = null;
        object? syncEngine = null;
        total = PricingEngineExports.CalculateTax(SmallSharpRuntime.Double(amount), SmallSharpRuntime.Double(rate));
        this.lastTotal = total;
        syncEngine = new OfflineSyncEngine();
        this.lastSyncReceipt = LocalSyncQueue.Enqueue(uid, "{\"status\":\"paid\"}");
        return this.lastSyncReceipt;
    }
}

public partial class MyCounterApp : CounterApp
{

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = base.ViewDispatch(model, dispatch); _ = SmallSharpRuntime.WidgetProp(_r1, "backgroundColor", new SmallSharpSymbol("blue")); return _r1; }))();
    }
}

public partial class AsyncDemoApp : SmallSharpMVUApp
{

    public override object? Init()
    {
        return SmallSharpRuntime.Dict((new SmallSharpSymbol("status"), "Idle"), (new SmallSharpSymbol("ticks"), 0), (new SmallSharpSymbol("response"), "Click Start Timer or Fetch HTTP"));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? rawType = null;
        object? msgType = null;
        rawType = SmallSharpRuntime.At(msg, new SmallSharpSymbol("type"));
        msgType = (SmallSharpRuntime.Bool(SmallSharpRuntime.Eq(rawType, null)) ? SmallSharpRuntime.CallBlock((Func<object?>)(() => { return msg; })) : SmallSharpRuntime.CallBlock((Func<object?>)(() => { return rawType; })));
        return SmallSharpRuntime.Match(msgType, (new SmallSharpSymbol("startTimer"), (Func<object?>)(() => { return SmallSharpRuntime.WithCmd(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("status"), "Timer running (800ms)..."), SmallSharpCmd.Delay(800, new SmallSharpSymbol("timerDone"), new SmallSharpSymbol("timer"))); })), (new SmallSharpSymbol("timerDone"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("status"), "Timer completed"), new SmallSharpSymbol("ticks"), SmallSharpRuntime.Add(SmallSharpRuntime.At(model, new SmallSharpSymbol("ticks")), 1)); })), (new SmallSharpSymbol("fetchHttp"), (Func<object?>)(() => { return SmallSharpRuntime.WithCmd(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("status"), "Fetching https://httpbin.org/uuid ..."), SmallSharpRuntime.TaskToCmd(SmallSharpHttp.Get("https://httpbin.org/uuid"), new SmallSharpSymbol("fetchHttp"), (Func<object?, object?>)((object? body) => { return SmallSharpRuntime.Dict((new SmallSharpSymbol("type"), new SmallSharpSymbol("httpLoaded")), (new SmallSharpSymbol("payload"), body)); }), (Func<object?, object?>)((object? err) => { return SmallSharpRuntime.Dict((new SmallSharpSymbol("type"), new SmallSharpSymbol("httpFailed")), (new SmallSharpSymbol("error"), err)); }))); })), (new SmallSharpSymbol("httpLoaded"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("status"), "HTTP Loaded"), new SmallSharpSymbol("response"), SmallSharpRuntime.At(msg, new SmallSharpSymbol("payload"))); })), (new SmallSharpSymbol("httpFailed"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("status"), "HTTP Error"), new SmallSharpSymbol("response"), SmallSharpRuntime.At(msg, new SmallSharpSymbol("error"))); })), (new SmallSharpSymbol("cancelAll"), (Func<object?>)(() => { return SmallSharpRuntime.WithCmd(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("status"), "Cancelled in-flight commands"), SmallSharpCmd.Batch(new List<object?> { SmallSharpCmd.Cancel(new SmallSharpSymbol("timer")), SmallSharpCmd.Cancel(new SmallSharpSymbol("fetchHttp")) })); })), (new SmallSharpSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new SmallSharpWidget("VerticalStack"); _ = SmallSharpRuntime.WidgetProp(_r1, "spacing", 14); _ = SmallSharpRuntime.WidgetProp(_r1, "padding", 20); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r2, "text", "SmallSharp Async MVU Demo"); _ = SmallSharpRuntime.WidgetProp(_r2, "fontSize", 24); return SmallSharpRuntime.WidgetFlag(_r2, "bold"); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r3, "text", SmallSharpRuntime.Concat("Status: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("status"))))); return SmallSharpRuntime.WidgetProp(_r3, "fontSize", 16); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r4 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r4, "text", SmallSharpRuntime.Concat("Completed Timers: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("ticks"))))); return SmallSharpRuntime.WidgetProp(_r4, "fontSize", 16); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r5 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r5, "text", SmallSharpRuntime.Concat("Response: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("response"))))); return SmallSharpRuntime.WidgetProp(_r5, "fontSize", 14); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r6 = new SmallSharpWidget("HorizontalStack"); _ = SmallSharpRuntime.WidgetProp(_r6, "spacing", 10); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r7 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r7, "text", "Start Timer (800ms)"); return SmallSharpRuntime.WidgetProp(_r7, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("startTimer")); })); }))()); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r8 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r8, "text", "Fetch HTTP"); return SmallSharpRuntime.WidgetProp(_r8, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("fetchHttp")); })); }))()); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r9 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r9, "text", "Cancel Active"); return SmallSharpRuntime.WidgetProp(_r9, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("cancelAll")); })); }))()); return _r6; }))()); return _r1; }))();
    }
}

public partial class AsyncTimerApp : SmallSharpMVUApp
{

    public override object? Init()
    {
        return SmallSharpRuntime.Dict((new SmallSharpSymbol("running"), false), (new SmallSharpSymbol("seconds"), 0), (new SmallSharpSymbol("banner"), "Ready"), (new SmallSharpSymbol("result"), "None"));
    }

    public override object? Subscriptions(object? model)
    {
        if (SmallSharpRuntime.Bool(SmallSharpRuntime.At(model, new SmallSharpSymbol("running"))))
        {
            return SmallSharpSub.Every(new SmallSharpSymbol("clock"), 1000, new SmallSharpSymbol("tick"));
        }
        return SmallSharpSub.None;
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        object? rawType = null;
        object? msgType = null;
        rawType = SmallSharpRuntime.At(msg, new SmallSharpSymbol("type"));
        msgType = (SmallSharpRuntime.Bool(SmallSharpRuntime.Eq(rawType, null)) ? SmallSharpRuntime.CallBlock((Func<object?>)(() => { return msg; })) : SmallSharpRuntime.CallBlock((Func<object?>)(() => { return rawType; })));
        return SmallSharpRuntime.Match(msgType, (new SmallSharpSymbol("toggle"), (Func<object?>)(() => { object? nextRunning = null; nextRunning = (SmallSharpRuntime.Bool(SmallSharpRuntime.At(model, new SmallSharpSymbol("running"))) ? SmallSharpRuntime.CallBlock((Func<object?>)(() => { return false; })) : SmallSharpRuntime.CallBlock((Func<object?>)(() => { return true; }))); return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("running"), nextRunning), new SmallSharpSymbol("banner"), (SmallSharpRuntime.Bool(nextRunning) ? SmallSharpRuntime.CallBlock((Func<object?>)(() => { return "Timer running"; })) : SmallSharpRuntime.CallBlock((Func<object?>)(() => { return "Timer paused"; })))); })), (new SmallSharpSymbol("tick"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("seconds"), SmallSharpRuntime.Add(SmallSharpRuntime.At(model, new SmallSharpSymbol("seconds")), 1)); })), (new SmallSharpSymbol("runJob"), (Func<object?>)(() => { return SmallSharpRuntime.WithCmd(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("banner"), "Computing in background..."), SmallSharpCmd.Run((Func<object?>)(() => { return SmallSharpRuntime.Mul(SmallSharpRuntime.Add(100, 25), 4); }), (Func<object?, object?>)((object? val) => { return SmallSharpRuntime.Dict((new SmallSharpSymbol("type"), new SmallSharpSymbol("jobDone")), (new SmallSharpSymbol("value"), val)); }), (Func<object?, object?>)((object? err) => { return SmallSharpRuntime.Dict((new SmallSharpSymbol("type"), new SmallSharpSymbol("jobFailed")), (new SmallSharpSymbol("error"), err)); }), new SmallSharpSymbol("compute"))); })), (new SmallSharpSymbol("jobDone"), (Func<object?>)(() => { return SmallSharpRuntime.WithCmd(SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("result"), SmallSharpRuntime.AsString(SmallSharpRuntime.At(msg, new SmallSharpSymbol("value")))), new SmallSharpSymbol("banner"), "Background job finished"), SmallSharpCmd.Delay(1200, new SmallSharpSymbol("clearBanner"))); })), (new SmallSharpSymbol("jobFailed"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("result"), SmallSharpRuntime.AsString(SmallSharpRuntime.At(msg, new SmallSharpSymbol("error")))), new SmallSharpSymbol("banner"), "Background job failed"); })), (new SmallSharpSymbol("cancelJob"), (Func<object?>)(() => { return SmallSharpRuntime.WithCmd(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("banner"), "Cancelled background job"), SmallSharpCmd.Batch(new List<object?> { SmallSharpCmd.Cancel(new SmallSharpSymbol("compute")), SmallSharpCmd.Delay(600, new SmallSharpSymbol("clearBanner")) })); })), (new SmallSharpSymbol("clearBanner"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("banner"), "Ready"); })), (new SmallSharpSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new SmallSharpWidget("VerticalStack"); _ = SmallSharpRuntime.WidgetProp(_r1, "spacing", 14); _ = SmallSharpRuntime.WidgetProp(_r1, "padding", 20); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r2 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r2, "text", "SmallSharp Multitasking (Cmd + Sub)"); _ = SmallSharpRuntime.WidgetProp(_r2, "fontSize", 22); return SmallSharpRuntime.WidgetFlag(_r2, "bold"); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r3 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r3, "text", SmallSharpRuntime.Concat("Elapsed Seconds: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("seconds"))))); return SmallSharpRuntime.WidgetProp(_r3, "fontSize", 18); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r4 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r4, "text", SmallSharpRuntime.Concat("Banner: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("banner"))))); return SmallSharpRuntime.WidgetProp(_r4, "fontSize", 15); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r5 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r5, "text", SmallSharpRuntime.Concat("Last Job Result: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("result"))))); return SmallSharpRuntime.WidgetProp(_r5, "fontSize", 15); }))()); _ = SmallSharpRuntime.WidgetAdd(_r1, ((Func<object?>)(() => { object? _r6 = new SmallSharpWidget("HorizontalStack"); _ = SmallSharpRuntime.WidgetProp(_r6, "spacing", 10); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r7 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r7, "text", "Start / Pause Timer"); return SmallSharpRuntime.WidgetProp(_r7, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("toggle")); })); }))()); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r8 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r8, "text", "Run Background Job"); return SmallSharpRuntime.WidgetProp(_r8, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("runJob")); })); }))()); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r9 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r9, "text", "Cancel Job"); return SmallSharpRuntime.WidgetProp(_r9, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("cancelJob")); })); }))()); return _r6; }))()); return _r1; }))();
    }
}

public partial class FlyoutMenuApp : SmallSharpMVUApp
{

    public override object? Init()
    {
        return SmallSharpRuntime.Dict((new SmallSharpSymbol("menuOpen"), false), (new SmallSharpSymbol("page"), "Home"));
    }

    public override object? UpdateModel(object? msg, object? model)
    {
        return SmallSharpRuntime.Match(msg, (new SmallSharpSymbol("toggleMenu"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("menuOpen"), (SmallSharpRuntime.Bool(SmallSharpRuntime.At(model, new SmallSharpSymbol("menuOpen"))) ? SmallSharpRuntime.CallBlock((Func<object?>)(() => { return false; })) : SmallSharpRuntime.CallBlock((Func<object?>)(() => { return true; })))); })), (new SmallSharpSymbol("closeMenu"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("menuOpen"), false); })), (new SmallSharpSymbol("showHome"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("page"), "Home"), new SmallSharpSymbol("menuOpen"), false); })), (new SmallSharpSymbol("showSettings"), (Func<object?>)(() => { return SmallSharpRuntime.AtPutImmutable(SmallSharpRuntime.AtPutImmutable(model, new SmallSharpSymbol("page"), "Settings"), new SmallSharpSymbol("menuOpen"), false); })), (new SmallSharpSymbol("_"), (Func<object?>)(() => { return model; })));
    }

    public override object? ViewDispatch(object? model, object? dispatch)
    {
        return ((Func<object?>)(() => { object? _r1 = new SmallSharpWidget("Flyout"); _ = SmallSharpRuntime.WidgetProp(_r1, "isOpen", SmallSharpRuntime.At(model, new SmallSharpSymbol("menuOpen"))); _ = SmallSharpRuntime.WidgetProp(_r1, "paneWidth", 250); _ = SmallSharpRuntime.WidgetProp(_r1, "onDismiss", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("closeMenu")); })); _ = SmallSharpRuntime.WidgetSetChild(_r1, 0, ((Func<object?>)(() => { object? _r2 = new SmallSharpWidget("VerticalStack"); _ = SmallSharpRuntime.WidgetProp(_r2, "spacing", 12); _ = SmallSharpRuntime.WidgetProp(_r2, "padding", 16); _ = SmallSharpRuntime.WidgetProp(_r2, "backgroundColor", "#1E1E2E"); _ = SmallSharpRuntime.WidgetAdd(_r2, ((Func<object?>)(() => { object? _r3 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r3, "text", "Menu"); _ = SmallSharpRuntime.WidgetProp(_r3, "fontSize", 20); _ = SmallSharpRuntime.WidgetFlag(_r3, "bold"); return _r3; }))()); _ = SmallSharpRuntime.WidgetAdd(_r2, ((Func<object?>)(() => { object? _r4 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r4, "text", "Home"); _ = SmallSharpRuntime.WidgetProp(_r4, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("showHome")); })); return _r4; }))()); _ = SmallSharpRuntime.WidgetAdd(_r2, ((Func<object?>)(() => { object? _r5 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r5, "text", "Settings"); _ = SmallSharpRuntime.WidgetProp(_r5, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("showSettings")); })); return _r5; }))()); return _r2; }))()); _ = SmallSharpRuntime.WidgetSetChild(_r1, 1, ((Func<object?>)(() => { object? _r6 = new SmallSharpWidget("VerticalStack"); _ = SmallSharpRuntime.WidgetProp(_r6, "spacing", 14); _ = SmallSharpRuntime.WidgetProp(_r6, "padding", 20); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r7 = new SmallSharpWidget("Button"); _ = SmallSharpRuntime.WidgetProp(_r7, "text", "Open menu"); _ = SmallSharpRuntime.WidgetProp(_r7, "onTap", (Func<object?>)(() => { return SmallSharpRuntime.CallBlock(dispatch, new SmallSharpSymbol("toggleMenu")); })); return _r7; }))()); _ = SmallSharpRuntime.WidgetAdd(_r6, ((Func<object?>)(() => { object? _r8 = new SmallSharpWidget("Label"); _ = SmallSharpRuntime.WidgetProp(_r8, "text", SmallSharpRuntime.Concat("Page: ", SmallSharpRuntime.AsString(SmallSharpRuntime.At(model, new SmallSharpSymbol("page"))))); _ = SmallSharpRuntime.WidgetProp(_r8, "fontSize", 22); _ = SmallSharpRuntime.WidgetFlag(_r8, "bold"); return _r8; }))()); return _r6; }))()); return _r1; }))();
    }
}

