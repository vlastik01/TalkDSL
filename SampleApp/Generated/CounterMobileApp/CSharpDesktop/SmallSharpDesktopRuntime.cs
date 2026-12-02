// Auto-generated SmallSharp Desktop Avalonia + CLR Runtime Host
#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Dynamic;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.IO;

namespace SmallSharp.Desktop;

public class SmalltalkDynamicObject : DynamicObject
{
    public virtual object? Yourself() => this;
    public virtual object? DoesNotUnderstand(string selector, object?[] args)
        => throw new MissingMethodException($"{GetType().Name} did not understand #{selector}");
}

public abstract class SmalltalkMVUAppBase : SmalltalkDynamicObject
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

    public static SmallSharpTask GetBytes(object? urlObj)
    {
        var url = SmallSharpRuntime.AsString(urlObj);
        var cts = new CancellationTokenSource();
        return new SmallSharpTask(RunGetBytesAsync(url, cts.Token), cts);
    }

    private static async Task<object?> RunGetAsync(string url, CancellationToken ct)
    {
        using var resp = await SharedClient.GetAsync(url, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new SmallSharpTaskException($"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase} ({url})");
        return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    private static async Task<object?> RunGetBytesAsync(string url, CancellationToken ct)
    {
        using var resp = await SharedClient.GetAsync(url, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new SmallSharpTaskException($"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase} ({url})");
        var bytes = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        return Convert.ToBase64String(bytes);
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

public static class SmalltalkClrRuntime
{
    public static object? SendDynamic(object? receiver, string methodName, params object?[] args)
    {
        if (receiver is null) return null;
        var method = receiver.GetType().GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance);
        if (method is not null)
            return method.Invoke(receiver, args);
        throw new MissingMethodException($"{receiver.GetType().Name}.{methodName}");
    }
}
public static class SmallSharpAppRegistry
{
    public static readonly string[] AvailableApps = new[] { "CounterApp", "TodoApp", "MyCounterApp", "AsyncDemoApp", "AsyncTimerApp", "FlyoutMenuApp" };
    public static SmalltalkMVUAppBase? Create(string name) => name switch
    {
        "CounterApp" => new CounterApp(),
        "TodoApp" => new TodoApp(),
        "MyCounterApp" => new MyCounterApp(),
        "AsyncDemoApp" => new AsyncDemoApp(),
        "AsyncTimerApp" => new AsyncTimerApp(),
        "FlyoutMenuApp" => new FlyoutMenuApp(),
        _ => null
    };
}

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var initialApp = args.FirstOrDefault(a => !a.StartsWith("--")) ?? "CounterApp";
        if (args.Contains("--smoke-test"))
        {
            RunSmokeTest(initialApp);
            return;
        }
        AppBuilder.Configure(() => new DesktopHostApp(initialApp))
            .UsePlatformDetect()
            .WithInterFont()
            .StartWithClassicDesktopLifetime(args);
    }

    private static void RunSmokeTest(string appName)
    {
        if (SmallSharpAppRegistry.Create(appName) is { } app)
        {
            var (model, initCmd) = SmallSharpTransition.Unwrap(app.Init());
            SmallSharpCmdRunner? runner = null;
            Func<object?, object?> dispatch = null!;
            dispatch = msg => { var (m, c) = SmallSharpTransition.Unwrap(app.UpdateModel(msg, model)); model = m; runner?.ReconcileSubscriptions(app.Subscriptions(model)); runner?.Execute(c); return null; };
            using var cmdRunner = new SmallSharpCmdRunner(msg => _ = dispatch(msg));
            runner = cmdRunner;
            cmdRunner.ReconcileSubscriptions(app.Subscriptions(model));
            cmdRunner.Execute(initCmd);
            var tree = app.ViewDispatch(model, dispatch) as SmallSharpWidget;
            Console.WriteLine($"[Desktop:{appName}] init={SmallSharpRuntime.FormatValue(model)} root={tree}");
            var btn = FindLastButton(tree);
            if (btn is not null)
            {
                SmallSharpRuntime.CallBlock(btn.GetProp("onTap"));
                Console.WriteLine($"[Desktop:{appName}] after tap={SmallSharpRuntime.FormatValue(model)}");
            }
        }
        var checkout = new CheckoutService();
        var receipt = checkout.ProcessOrderAmountTaxRateUserId(100, 0.08, "desktop-user");
        Console.WriteLine($"[Desktop:CheckoutService] total={checkout.lastTotal} receipt={receipt}");
    }

    private static SmallSharpWidget? FindLastButton(SmallSharpWidget? node)
    {
        if (node is null) return null;
        SmallSharpWidget? found = node.Kind == "Button" ? node : null;
        foreach (var child in node.Children)
        {
            if (FindLastButton(child) is { } b) found = b;
        }
        return found;
    }
}

public class DesktopHostApp : Application
{
    private readonly string _initialApp;
    public DesktopHostApp(string initialApp) => _initialApp = initialApp;
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        // Light Fluent chrome matches MAUI ContentPage defaults.
        RequestedThemeVariant = ThemeVariant.Light;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new SmallSharpMvuWindow("CounterMobileApp", _initialApp);
        }
        base.OnFrameworkInitializationCompleted();
    }
}

public sealed class SmallSharpMvuWindow : Window, IDisposable
{
    private readonly string _projectName;
    private readonly Border _host = new()
    {
        Padding = new Thickness(0),
        Background = new SolidColorBrush(Color.Parse("#FFFFFF"))
    };
    private readonly TextBlock _stateBar = new()
    {
        FontFamily = new FontFamily("Menlo, Consolas, monospace"),
        FontSize = 12,
        Foreground = new SolidColorBrush(Color.Parse("#3A3A3C"))
    };
    private SmalltalkMVUAppBase? _app;
    private object? _model;
    private SmallSharpCmdRunner? _cmdRunner;
    private volatile bool _isClosed;
    /// <summary>Survives full-tree rebuilds so overlay light-dismiss stays armed while the pane stays open.</summary>
    private bool _flyoutDismissArmed;
    private bool _flyoutWasOpen;
    private readonly Dictionary<string, TextBox> _textFieldsByFocusKey = new(StringComparer.OrdinalIgnoreCase);
    private string? _forceFocusKey;
    private readonly List<Vector> _retainScrollOffsets = new();
    private string? _scrollNavKey;
    private int _scrollRestoreIndex;
    private int _scrollRestoreGeneration;
    /// <summary>TalkDSL userAppTheme: — resolve AppThemeBinding without flipping Fluent chrome.</summary>
    private bool _userAppThemeIsDark;

    public SmallSharpMvuWindow(string projectName, string initialApp)
    {
        _projectName = projectName;
        Width = 860;
        Height = 620;
        Background = new SolidColorBrush(Color.Parse("#FFFFFF"));

        Closed += (_, _) => Dispose();

        var selector = new ComboBox
        {
            ItemsSource = SmallSharpAppRegistry.AvailableApps,
            SelectedItem = SmallSharpAppRegistry.AvailableApps.Contains(initialApp)
                ? initialApp
                : SmallSharpAppRegistry.AvailableApps.FirstOrDefault(),
            MinWidth = 200
        };
        selector.SelectionChanged += (_, _) =>
        {
            if (selector.SelectedItem is string name)
                LoadApp(name);
        };

        var header = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#F2F2F7")),
            BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 10),
            Child = new DockPanel
            {
                Children =
                {
                    new TextBlock
                    {
                        Text = $"{projectName} — Native C# Desktop",
                        FontWeight = FontWeight.SemiBold,
                        FontSize = 15,
                        Foreground = new SolidColorBrush(Color.Parse("#1C1C1E")),
                        VerticalAlignment = VerticalAlignment.Center
                    },
                    selector
                }
            }
        };
        DockPanel.SetDock(selector, Dock.Right);

        var footer = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#F2F2F7")),
            BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(14, 8),
            Child = _stateBar
        };

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(header);
        root.Children.Add(footer);
        root.Children.Add(_host);
        Content = root;

        var startName = selector.SelectedItem as string ?? initialApp;
        LoadApp(startName);
    }

    public void Dispose()
    {
        if (_isClosed && _cmdRunner is null) return;
        _isClosed = true;
        _cmdRunner?.Dispose();
        _cmdRunner = null;
    }

    private void LoadApp(string appName)
    {
        if (_isClosed) return;
        _cmdRunner?.Dispose();
        _cmdRunner = null;
        _flyoutDismissArmed = false;
        _flyoutWasOpen = false;
        _app = SmallSharpAppRegistry.Create(appName);
        Title = $"{_projectName} — Native Desktop Build ({appName})";
        if (_app is null)
        {
            _host.Child = new TextBlock
            {
                Text = $"No MVU app named '{appName}' found.",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _stateBar.Text = "State: (none)";
            return;
        }
        _cmdRunner = new SmallSharpCmdRunner(msg =>
            Dispatcher.UIThread.Post(() => DispatchMessage(msg)));
        _cmdRunner.StateChanged += RefreshStateBar;
        var (initModel, initCmd) = SmallSharpTransition.Unwrap(_app.Init());
        _model = initModel;
        _cmdRunner.ReconcileSubscriptions(_app.Subscriptions(_model));
        RenderCurrentModel();
        _cmdRunner.Execute(initCmd);
    }

    private void DispatchMessage(object? msg)
    {
        if (_isClosed || _app is null) return;
        var (nextModel, nextCmd) = SmallSharpTransition.Unwrap(_app.UpdateModel(msg, _model));
        _model = nextModel;
        _cmdRunner?.ReconcileSubscriptions(_app.Subscriptions(_model));
        RenderCurrentModel();
        _cmdRunner?.Execute(nextCmd);
    }

    private string FormatStateBarText()
    {
        var baseText = "State: " + SmallSharpRuntime.FormatValue(_model);
        var tasks = _cmdRunner?.InFlightCount ?? 0;
        var subs = _cmdRunner?.ActiveSubscriptionCount ?? 0;
        return (tasks > 0 || subs > 0)
            ? $"{baseText}  |  Tasks: {tasks}, Subs: {subs}"
            : baseText;
    }

    private void RefreshStateBar()
    {
        if (_isClosed) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosed) return;
            _stateBar.Text = FormatStateBarText();
        });
    }

    private void RenderCurrentModel()
    {
        if (_isClosed || _app is null) return;
        Func<object?, object?> dispatch = msg =>
        {
            DispatchMessage(msg);
            return null;
        };

        var view = _app.ViewDispatch(_model, dispatch);
        CaptureScrollOffsets();
        _scrollRestoreIndex = 0;
        _scrollRestoreGeneration++;
        _textFieldsByFocusKey.Clear();
        _host.Child = view is SmallSharpWidget widget
            ? BuildControl(widget)
            : new TextBlock { Text = SmallSharpRuntime.FormatValue(view) };
        _stateBar.Text = FormatStateBarText();
        RestoreScrollOffsets(_scrollRestoreGeneration);
    }

    private void CaptureScrollOffsets()
    {
        _retainScrollOffsets.Clear();
        var navKey = GetScrollNavigationKey(_model);
        if (!string.Equals(navKey, _scrollNavKey, StringComparison.Ordinal))
        {
            _scrollNavKey = navKey;
            return;
        }

        if (_host.Child is null) return;
        foreach (var sv in _host.GetVisualDescendants().OfType<ScrollViewer>())
            _retainScrollOffsets.Add(sv.Offset);
    }

    private void ApplyRetainedScrollOffset(ScrollViewer sv)
    {
        if (_scrollRestoreIndex >= _retainScrollOffsets.Count) return;
        var offset = _retainScrollOffsets[_scrollRestoreIndex++];
        sv.Offset = offset;
        void OnLayout(object? sender, EventArgs e)
        {
            sv.LayoutUpdated -= OnLayout;
            if (_isClosed) return;
            if (sv.Offset != offset)
                sv.Offset = offset;
        }
        sv.LayoutUpdated += OnLayout;
    }

    private void RestoreScrollOffsets(int generation)
    {
        if (_retainScrollOffsets.Count == 0) return;
        var offsets = _retainScrollOffsets.ToArray();
        ApplyScrollOffsetsNow(offsets);
        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosed || generation != _scrollRestoreGeneration) return;
            ApplyScrollOffsetsNow(offsets);
        }, DispatcherPriority.Render);
    }

    private void ApplyScrollOffsetsNow(IReadOnlyList<Vector> offsets)
    {
        if (_host.Child is null) return;
        var i = 0;
        foreach (var sv in _host.GetVisualDescendants().OfType<ScrollViewer>())
        {
            if (i >= offsets.Count) break;
            var offset = offsets[i++];
            if (sv.Offset != offset)
                sv.Offset = offset;
        }
    }

    private static string GetScrollNavigationKey(object? model)
    {
        if (model is not Dictionary<object, object?> dict)
            return model?.GetType().Name ?? "";

        static string Lookup(Dictionary<object, object?> d, string name)
        {
            foreach (var kv in d)
            {
                var k = kv.Key?.ToString()?.TrimStart('#') ?? "";
                if (string.Equals(k, name, StringComparison.OrdinalIgnoreCase))
                    return kv.Value?.ToString() ?? "";
            }
            return "";
        }

        return Lookup(dict, "route") + "|" + Lookup(dict, "sample");
    }

    private Control BuildControl(SmallSharpWidget node)
    {
        ApplyUserAppThemeFromNode(node);

        Control control;
        bool handlesOwnBoxStyles = false;

        switch (node.Kind)
        {
            case "VerticalStack":
            {
                var sp = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Spacing = node.DoubleProp("spacing", 8)
                };
                ApplyStackAlignment(sp, node, isVertical: true);
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                control = sp;
                break;
            }
            case "HorizontalStack":
            case "ResponsiveStack":
            {
                var sp = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = node.DoubleProp("spacing", 8)
                };
                ApplyStackAlignment(sp, node, isVertical: false);
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                control = sp;
                break;
            }
            case "Overlay":
            {
                var grid = new Grid
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                foreach (var c in node.Children)
                {
                    var layer = BuildControl(c);
                    layer.HorizontalAlignment = HorizontalAlignment.Stretch;
                    layer.VerticalAlignment = VerticalAlignment.Stretch;
                    grid.Children.Add(layer);
                }
                control = grid;
                handlesOwnBoxStyles = true;
                break;
            }
            case "ModalLayer":
            {
                var scrim = ParseBrush(node.GetProp("backgroundColor"))
                    ?? new SolidColorBrush(Color.Parse("#66000000"));
                var dim = new Border
                {
                    Background = scrim,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    IsHitTestVisible = true
                };
                if (node.Children.Count > 0)
                {
                    var sheet = BuildControl(node.Children[0]);
                    sheet.HorizontalAlignment = HorizontalAlignment.Center;
                    sheet.VerticalAlignment = VerticalAlignment.Center;
                    dim.Child = sheet;
                }
                control = dim;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Card":
            {
                var sp = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Spacing = node.DoubleProp("spacing", 8)
                };
                foreach (var c in node.Children)
                {
                    var built = BuildControl(c);
                    if (c.TryGetDoubleProp("width", out _))
                        built.HorizontalAlignment = HorizontalAlignment.Left;
                    sp.Children.Add(built);
                }
                control = new Border
                {
                    Background = ParseBrush(node.GetProp("backgroundColor"))
                        ?? new SolidColorBrush(Color.Parse("#FFFFFF")),
                    Padding = new Thickness(node.DoubleProp("padding", 16)),
                    CornerRadius = new CornerRadius(node.DoubleProp("cornerRadius", 10)),
                    BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
                    BorderThickness = new Thickness(1),
                    Child = sp
                };
                handlesOwnBoxStyles = true;
                break;
            }
            case "ScrollView":
            {
                var orient = node.GetProp("orientation")?.ToString()?.TrimStart('#');
                var isHoriz = string.Equals(orient, "horizontal", StringComparison.OrdinalIgnoreCase);
                var sp = new StackPanel
                {
                    Orientation = isHoriz ? Orientation.Horizontal : Orientation.Vertical,
                    Spacing = node.DoubleProp("spacing", 8)
                };
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                var pageScroll = new ScrollViewer
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalScrollBarVisibility = isHoriz
                        ? Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
                        : Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = isHoriz
                        ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
                        : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                    Content = sp
                };
                ApplyRetainedScrollOffset(pageScroll);
                control = pageScroll;
                break;
            }
            case "Label":
            {
                var tb = new TextBlock
                {
                    Text = node.StringProp("text", ""),
                    FontSize = node.DoubleProp("fontSize", 16),
                    FontWeight = node.BoolProp("bold") ? FontWeight.Bold : FontWeight.Normal,
                    FontStyle = node.BoolProp("italic") ? FontStyle.Italic : FontStyle.Normal,
                    TextWrapping = TextWrapping.Wrap,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Foreground = ParseBrush(node.GetProp("foregroundColor") ?? node.GetProp("color"))
                        ?? new SolidColorBrush(Color.Parse("#1C1C1E"))
                };
                var labelTap = node.GetProp("onTap");
                var labelAnim = node.GetProp("animateOnTap");
                if (labelAnim is not null)
                {
                    // Animate-only label: pulse on tap, no list-style gray chrome.
                    var hit = new Border
                    {
                        Background = Brushes.Transparent,
                        Child = tb,
                        Cursor = new Cursor(StandardCursorType.Hand)
                    };
                    hit.PointerPressed += (_, e) =>
                    {
                        if (!e.GetCurrentPoint(hit).Properties.IsLeftButtonPressed) return;
                        PlayWidgetAnimation(hit, labelAnim);
                        if (labelTap is not null) SmallSharpRuntime.CallBlock(labelTap);
                        e.Handled = true;
                    };
                    control = hit;
                    handlesOwnBoxStyles = true;
                }
                else if (labelTap is not null)
                {
                    var hit = new Border
                    {
                        Background = Brushes.Transparent,
                        Child = tb,
                        Cursor = new Cursor(StandardCursorType.Hand)
                    };
                    var hoverBg = new SolidColorBrush(Color.Parse("#F2F2F7"));
                    hit.PointerEntered += (_, _) => hit.Background = hoverBg;
                    hit.PointerExited += (_, _) => hit.Background = Brushes.Transparent;
                    hit.PointerPressed += (_, e) =>
                    {
                        if (!e.GetCurrentPoint(hit).Properties.IsLeftButtonPressed) return;
                        if (labelTap is not null) SmallSharpRuntime.CallBlock(labelTap);
                        e.Handled = true;
                    };
                    control = hit;
                    handlesOwnBoxStyles = true;
                }
                else
                {
                    control = tb;
                }
                break;
            }
            case "Button":
            {
                // Border-based control — Avalonia.Button Fluent :pointerover hides custom fills.
                var bg = ParseBrush(node.GetProp("backgroundColor"));
                var fg = ParseBrush(node.GetProp("foregroundColor") ?? node.GetProp("color"));
                var isTransparent = bg is null || (bg is SolidColorBrush tscb && tscb.Color.A < 8);
                var isWhiteFill = bg is SolidColorBrush wscb && wscb.Color.A > 200 &&
                    wscb.Color.R > 240 && wscb.Color.G > 240 && wscb.Color.B > 240 && !isTransparent;
                var bgBrush = bg ?? Brushes.Transparent;
                var fgBrush = fg ?? new SolidColorBrush(Color.Parse("#007AFF"));
                var borderBrush = isWhiteFill
                    ? (IBrush)new SolidColorBrush(Color.Parse("#C6C6C8"))
                    : Brushes.Transparent;
                var btnText = node.StringProp("text", "Button");
                var imageSource = node.StringProp("imageSource", "");
                var hasImage = !string.IsNullOrWhiteSpace(imageSource);
                Control btnContent;
                if (hasImage)
                {
                    var iconW = node.DoubleProp("imageWidth", 48);
                    var iconH = node.DoubleProp("imageHeight", 48);
                    var icon = BuildDesktopImageVisual(imageSource, iconW, iconH);
                    if (string.IsNullOrWhiteSpace(btnText))
                    {
                        btnContent = icon;
                    }
                    else
                    {
                        var label = new TextBlock
                        {
                            Text = btnText,
                            Foreground = fgBrush,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        var row = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 10,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        row.Children.Add(icon);
                        row.Children.Add(label);
                        btnContent = row;
                    }
                }
                else
                {
                    btnContent = new TextBlock
                    {
                        Text = btnText,
                        Foreground = fgBrush,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                }
                var btn = new Border
                {
                    Background = bgBrush,
                    BorderBrush = borderBrush,
                    BorderThickness = isWhiteFill ? new Thickness(1) : new Thickness(0),
                    CornerRadius = node.TryGetDoubleProp("cornerRadius", out var cr)
                        ? new CornerRadius(cr)
                        : new CornerRadius(isWhiteFill || isTransparent ? 8 : 0),
                    Padding = node.TryGetDoubleProp("padding", out var pad)
                        ? new Thickness(pad)
                        : new Thickness(8, 6),
                    HorizontalAlignment = hasImage ? HorizontalAlignment.Left : HorizontalAlignment.Stretch,
                    MinHeight = hasImage ? 0 : 44,
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Child = btnContent
                };
                var onTap = node.GetProp("onTap");
                var hoverBg = isTransparent || isWhiteFill
                    ? (IBrush)new SolidColorBrush(Color.Parse("#F2F2F7"))
                    : DarkenBrush(bgBrush, 0.12);
                var pressedBg = DarkenBrush(hoverBg, 0.08);
                btn.PointerEntered += (_, _) => btn.Background = hoverBg;
                btn.PointerExited += (_, _) => btn.Background = bgBrush;
                btn.PointerPressed += (_, e) =>
                {
                    if (e.GetCurrentPoint(btn).Properties.IsLeftButtonPressed)
                    {
                        btn.Background = pressedBg;
                        e.Handled = true;
                    }
                };
                btn.PointerReleased += (_, e) =>
                {
                    btn.Background = btn.IsPointerOver ? hoverBg : bgBrush;
                    if (e.InitialPressMouseButton == MouseButton.Left && onTap is not null)
                        SmallSharpRuntime.CallBlock(onTap);
                    e.Handled = true;
                };
                control = btn;
                handlesOwnBoxStyles = true;
                break;
            }
            case "ImageButton":
            {
                goto case "Image";
            }
            case "AvatarView":
            {
                var src = node.StringProp("source", "");
                if (string.IsNullOrWhiteSpace(src))
                    src = node.StringProp("imageSource", "");
                var w = node.DoubleProp("width", 128);
                var h = node.DoubleProp("height", 128);
                var borderWidth = node.DoubleProp("borderWidth", 2);
                var corners = ParseDesktopCornerRadius(node.GetProp("cornerRadius"), 32);
                IBrush stroke;
                var startRaw = node.StringProp("borderBrushStart", "");
                var endRaw = node.StringProp("borderBrushEnd", "");
                if (!string.IsNullOrWhiteSpace(startRaw) && !string.IsNullOrWhiteSpace(endRaw) &&
                    ParseBrush(startRaw) is SolidColorBrush startBrush &&
                    ParseBrush(endRaw) is SolidColorBrush endBrush)
                {
                    stroke = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(startBrush.Color, 0.1),
                            new GradientStop(endBrush.Color, 1.0)
                        }
                    };
                }
                else
                {
                    stroke = ParseBrush(node.GetProp("borderColor") ?? node.GetProp("stroke"))
                             ?? new SolidColorBrush(Color.Parse("#2196F3"));
                }
                control = new Border
                {
                    Width = w,
                    Height = h,
                    BorderThickness = new Thickness(Math.Max(0, borderWidth)),
                    BorderBrush = stroke,
                    CornerRadius = corners,
                    Background = ParseBrush(node.GetProp("backgroundColor")) ?? Brushes.Transparent,
                    ClipToBounds = true,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Child = BuildDesktopImageVisual(src, Math.Max(1, w - borderWidth * 2), Math.Max(1, h - borderWidth * 2))
                };
                handlesOwnBoxStyles = true;
                break;
            }
            case "Picker":
            {
                var pickItems = new List<string>();
                if (node.GetProp("items") is IEnumerable<object?> rawPickItems)
                {
                    foreach (var item in rawPickItems)
                    {
                        var label = SmallSharpRuntime.AsString(item);
                        if (!string.IsNullOrEmpty(label))
                            pickItems.Add(label);
                    }
                }
                var pickSelected = node.GetProp("selectedItem")?.ToString() ?? "";
                var combo = new ComboBox
                {
                    ItemsSource = pickItems,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    MinHeight = 40,
                    MinWidth = 180,
                    Margin = new Thickness(0, 4)
                };
                if (!string.IsNullOrEmpty(pickSelected))
                {
                    var idx = pickItems.FindIndex(i => string.Equals(i, pickSelected, StringComparison.Ordinal));
                    if (idx >= 0) combo.SelectedIndex = idx;
                }
                var onPick = node.GetProp("onSelect");
                if (onPick is not null)
                {
                    combo.SelectionChanged += (_, _) =>
                    {
                        if (combo.SelectedItem is not string pick) return;
                        if (string.Equals(pick, pickSelected, StringComparison.Ordinal)) return;
                        pickSelected = pick;
                        SmallSharpRuntime.CallBlock(onPick, pick);
                    };
                }
                control = combo;
                handlesOwnBoxStyles = true;
                break;
            }
            case "DatePicker":
            {
                // Composed field + Calendar popup (CalendarDatePicker collapses under StackPanel).
                var raw = node.StringProp("value", "") is { Length: > 0 } v
                    ? v
                    : node.StringProp("date", "");
                DateTime? selected = null;
                if (DateTime.TryParseExact(
                        raw.Trim(),
                        new[] { "yyyy-MM-dd", "M/d/yyyy", "MM/dd/yyyy" },
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None,
                        out var parsed) ||
                    DateTime.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out parsed))
                    selected = parsed.Date;
                var enUs = System.Globalization.CultureInfo.GetCultureInfo("en-US");
                var display = new TextBlock
                {
                    Text = selected is { } d ? d.ToString("M/d/yyyy", enUs) : "",
                    VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 14,
                    Foreground = new SolidColorBrush(Color.Parse("#1C1C1E")),
                    TextWrapping = TextWrapping.NoWrap
                };
                var caret = new TextBlock
                {
                    Text = "▾",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.Parse("#3A3A3C")),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                DockPanel.SetDock(caret, Dock.Right);
                var row = new DockPanel { LastChildFill = true };
                row.Children.Add(caret);
                row.Children.Add(display);
                var calendar = new Calendar
                {
                    SelectionMode = CalendarSelectionMode.SingleDate,
                    Width = 280,
                    Height = 300
                };
                if (selected is { } sel)
                {
                    calendar.SelectedDate = sel;
                    calendar.DisplayDate = sel;
                }
                var popup = new Avalonia.Controls.Primitives.Popup
                {
                    Placement = PlacementMode.Bottom,
                    IsLightDismissEnabled = true,
                    Child = new Border
                    {
                        Background = new SolidColorBrush(Color.Parse("#FFFFFF")),
                        BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(4),
                        Child = calendar
                    }
                };
                var field = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#FFFFFF")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#8E8E93")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(12, 8),
                    MinHeight = 40,
                    MinWidth = 220,
                    Width = 260,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(16, 8),
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Child = row
                };
                popup.PlacementTarget = field;
                var root = new Panel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children = { field, popup }
                };
                field.PointerPressed += (_, e) =>
                {
                    popup.IsOpen = !popup.IsOpen;
                    e.Handled = true;
                };
                var onChange = node.GetProp("onChange");
                var last = selected?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "";
                calendar.SelectedDatesChanged += (_, _) =>
                {
                    var nowDate = calendar.SelectedDate;
                    var now = nowDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "";
                    if (string.Equals(now, last, StringComparison.Ordinal))
                    {
                        popup.IsOpen = false;
                        return;
                    }
                    last = now;
                    display.Text = nowDate is { } nd ? nd.ToString("M/d/yyyy", enUs) : "";
                    popup.IsOpen = false;
                    if (onChange is not null)
                        SmallSharpRuntime.CallBlock(onChange, now);
                };
                control = root;
                handlesOwnBoxStyles = true;
                break;
            }
            case "TextField":
            {
                var tb = new TextBox
                {
                    Text = node.StringProp("text", ""),
                    Watermark = node.StringProp("placeholder", ""),
                    MinHeight = 40,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                var bg = ParseBrush(node.GetProp("backgroundColor"));
                IBrush surface = bg is null || IsTransparentBrush(bg)
                    ? new SolidColorBrush(Color.Parse("#FFFFFF"))
                    : bg;
                // Keep declared fill on hover/focus — do not invent shade colors.
                PinTextFieldSurface(tb, surface);
                var fg = ParseBrush(node.GetProp("foregroundColor") ?? node.GetProp("color"));
                if (fg is not null) tb.Foreground = fg;
                else tb.Foreground = new SolidColorBrush(Color.Parse("#1C1C1E"));
                // borderColor: = idle; focusBorderColor: = focused (FocusBorderEffect bake).
                var idleBorder = ParseBrush(node.GetProp("borderColor") ?? node.GetProp("stroke"))
                    ?? new SolidColorBrush(Color.Parse("#C6C6C8"));
                var focusBorder = ParseBrush(node.GetProp("focusBorderColor"))
                    ?? new SolidColorBrush(Color.Parse("#007AFF"));
                void ApplyTextFieldBorder(bool focused)
                {
                    tb.BorderBrush = focused ? focusBorder : idleBorder;
                    tb.BorderThickness = new Avalonia.Thickness(focused && focusBorder is not null ? 2 : 1);
                }
                ApplyTextFieldBorder(false);
                tb.GotFocus += (_, _) => ApplyTextFieldBorder(true);
                tb.LostFocus += (_, _) => ApplyTextFieldBorder(false);
                var onChange = node.GetProp("onChange");
                if (onChange is not null)
                {
                    // Skip duplicate TextChanged (realization / rebuild) so bound text: + onChange:
                    // cannot flood the MVU queue and freeze the window.
                    var lastDispatched = tb.Text ?? "";
                    tb.TextChanged += (_, _) =>
                    {
                        var now = tb.Text ?? "";
                        if (string.Equals(now, lastDispatched, StringComparison.Ordinal))
                            return;
                        lastDispatched = now;
                        SmallSharpRuntime.CallBlock(onChange, now);
                    };
                }
                RegisterTextFieldFocusKey(tb, node);
                var onSubmit = node.GetProp("onSubmit");
                var nextFocusKey = node.StringProp("nextFocusKey", "").Trim().TrimStart('#');
                if (onSubmit is not null || nextFocusKey.Length > 0)
                {
                    void OnSubmitKey(object? _, KeyEventArgs e)
                    {
                        if (e.Key != Avalonia.Input.Key.Enter && e.Key != Avalonia.Input.Key.Return)
                            return;
                        if (tb.AcceptsReturn) return;
                        e.Handled = true;
                        if (onSubmit is not null)
                            SmallSharpRuntime.CallBlock(onSubmit);
                        if (nextFocusKey.Length > 0)
                            FocusTextFieldByKey(nextFocusKey);
                    }
                    tb.AddHandler(InputElement.KeyDownEvent, OnSubmitKey,
                        RoutingStrategies.Tunnel, handledEventsToo: true);
                }
                var tapAnim = node.GetProp("animateOnTap");
                var onTap = node.GetProp("onTap");
                if (onTap is not null || tapAnim is not null)
                {
                    tb.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
                    {
                        if (!e.GetCurrentPoint(tb).Properties.IsLeftButtonPressed) return;
                        if (tapAnim is not null) PlayWidgetAnimation(tb, tapAnim);
                        if (onTap is not null) SmallSharpRuntime.CallBlock(onTap);
                    }, RoutingStrategies.Tunnel, handledEventsToo: true);
                }
                if (node.BoolProp("multiline") || node.BoolProp("acceptsReturn"))
                {
                    tb.AcceptsReturn = true;
                    tb.TextWrapping = TextWrapping.Wrap;
                    if (!node.TryGetDoubleProp("height", out _))
                        tb.MinHeight = 120;
                }
                if (node.BoolProp("selectAllOnFocus"))
                {
                    tb.GotFocus += (_, _) =>
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (!tb.IsFocused) return;
                            if (string.IsNullOrEmpty(tb.Text)) return;
                            tb.SelectAll();
                        }, DispatcherPriority.Input);
                    };
                }
                control = tb;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Slider":
            {
                var min = node.DoubleProp("min", 0);
                var max = node.DoubleProp("max", 1);
                if (max < min) (min, max) = (max, min);
                var value = Math.Clamp(node.DoubleProp("value", min), min, max);
                var slider = new Slider
                {
                    Minimum = min,
                    Maximum = max,
                    Value = value,
                    MinHeight = 44,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Focusable = true
                };
                var accent = ParseBrush(node.GetProp("foregroundColor") ?? node.GetProp("color"));
                if (accent is not null) slider.Foreground = accent;
                // Defer MVU onChange until pointer release — rebuild mid-drag kills the thumb.
                var onChange = node.GetProp("onChange");
                if (onChange is not null)
                {
                    var dragging = false;
                    var lastCommitted = value;
                    void CommitIfChanged()
                    {
                        if (Math.Abs(slider.Value - lastCommitted) < 0.0001) return;
                        lastCommitted = slider.Value;
                        SmallSharpRuntime.CallBlock(onChange, slider.Value);
                    }
                    slider.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
                    {
                        if (e.GetCurrentPoint(slider).Properties.IsLeftButtonPressed ||
                            e.Pointer.Type == PointerType.Touch ||
                            e.Pointer.Type == PointerType.Pen)
                            dragging = true;
                    }, RoutingStrategies.Tunnel, handledEventsToo: true);
                    slider.AddHandler(InputElement.PointerReleasedEvent, (_, _) =>
                    {
                        if (!dragging) return;
                        dragging = false;
                        CommitIfChanged();
                    }, RoutingStrategies.Tunnel, handledEventsToo: true);
                    slider.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) =>
                    {
                        if (!dragging) return;
                        dragging = false;
                        CommitIfChanged();
                    }, RoutingStrategies.Bubble, handledEventsToo: true);
                    slider.ValueChanged += (_, _) =>
                    {
                        if (dragging) return;
                        CommitIfChanged();
                    };
                }
                control = slider;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Stepper":
            {
                var min = node.DoubleProp("min", 0);
                var max = node.DoubleProp("max", 1);
                if (max < min) (min, max) = (max, min);
                var step = node.DoubleProp("increment", 1);
                if (step <= 0) step = 1;
                var value = Math.Clamp(node.DoubleProp("value", min), min, max);
                var valueLabel = new TextBlock
                {
                    Text = Math.Round(value, 4).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture),
                    MinWidth = 48,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                Button MakeStep(string caption) => new() { Content = caption, MinWidth = 36, MinHeight = 32, Padding = new Thickness(8, 4) };
                var minus = MakeStep("−");
                var plus = MakeStep("+");
                void EmitStep(double next)
                {
                    next = Math.Clamp(next, min, max);
                    value = next;
                    valueLabel.Text = Math.Round(value, 4).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
                    var onChange = node.GetProp("onChange");
                    if (onChange is not null) SmallSharpRuntime.CallBlock(onChange, value);
                }
                minus.Click += (_, _) => EmitStep(value - step);
                plus.Click += (_, _) => EmitStep(value + step);
                row.Children.Add(minus);
                row.Children.Add(valueLabel);
                row.Children.Add(plus);
                control = row;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Switch":
            {
                var ts = new ToggleSwitch
                {
                    IsChecked = node.BoolProp("isOn")
                };
                var label = node.StringProp("text", "");
                if (!string.IsNullOrEmpty(label))
                {
                    ts.OnContent = label;
                    ts.OffContent = label;
                }
                var fg = ParseBrush(node.GetProp("foregroundColor") ?? node.GetProp("color"));
                if (fg is not null) ts.Foreground = fg;
                var onChange = node.GetProp("onChange");
                if (onChange is not null)
                    ts.IsCheckedChanged += (_, _) => SmallSharpRuntime.CallBlock(onChange, ts.IsChecked == true);
                control = ts;
                handlesOwnBoxStyles = true;
                break;
            }
            case "CheckBox":
            {
                var isChecked = node.BoolProp("isChecked") || node.BoolProp("isOn");
                var cb = new CheckBox
                {
                    IsChecked = isChecked,
                    Content = node.StringProp("text", "")
                };
                var cbFg = ParseBrush(node.GetProp("foregroundColor") ?? node.GetProp("color"));
                if (cbFg is not null) cb.Foreground = cbFg;
                var cbChange = node.GetProp("onChange");
                if (cbChange is not null)
                    cb.IsCheckedChanged += (_, _) => SmallSharpRuntime.CallBlock(cbChange, cb.IsChecked == true);
                control = cb;
                handlesOwnBoxStyles = true;
                break;
            }
            case "ListView":
            {
                var sp = new StackPanel { Spacing = 0 };
                var onSelect = node.GetProp("onSelect") ?? node.GetProp("onTap");
                var selected = node.GetProp("selectedItem")?.ToString();
                var itemFg = ParseBrush(node.GetProp("foregroundColor") ?? node.GetProp("color"))
                    ?? new SolidColorBrush(Color.Parse("#1C1C1E"));
                if (node.GetProp("items") is IEnumerable<object?> items)
                {
                    var list = items.ToList();
                    for (var i = 0; i < list.Count; i++)
                    {
                        var item = list[i];
                        var label = SmallSharpRuntime.AsString(item);
                        var isSelected = !string.IsNullOrEmpty(selected) &&
                            string.Equals(label, selected, StringComparison.Ordinal);
                        var idleBg = new SolidColorBrush(Color.Parse(isSelected ? "#D1D1D6" : "#FFFFFF"));
                        var hoverBg = new SolidColorBrush(Color.Parse(isSelected ? "#C7C7CC" : "#F2F2F7"));
                        var pressedBg = DarkenBrush(hoverBg, 0.08);
                        var row = new Border
                        {
                            Background = idleBg,
                            BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
                            BorderThickness = new Thickness(0, 0, 0, i == list.Count - 1 ? 0 : 1),
                            Padding = new Thickness(16, 12),
                            MinHeight = 44,
                            HorizontalAlignment = HorizontalAlignment.Stretch,
                            Child = new TextBlock
                            {
                                Text = label,
                                FontSize = 17,
                                Foreground = itemFg,
                                VerticalAlignment = VerticalAlignment.Center
                            }
                        };
                        row.PointerEntered += (_, _) => row.Background = hoverBg;
                        row.PointerExited += (_, _) => row.Background = idleBg;
                        if (onSelect is not null)
                        {
                            var captured = item;
                            row.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
                            row.PointerPressed += (_, e) =>
                            {
                                if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
                                {
                                    row.Background = pressedBg;
                                    e.Handled = true;
                                }
                            };
                            row.PointerReleased += (_, e) =>
                            {
                                row.Background = row.IsPointerOver ? hoverBg : idleBg;
                                if (e.InitialPressMouseButton == MouseButton.Left)
                                    SmallSharpRuntime.CallBlock(onSelect, captured);
                                e.Handled = true;
                            };
                        }
                        sp.Children.Add(row);
                    }
                }
                var listScroll = new ScrollViewer
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                    Content = new Border
                    {
                        Background = new SolidColorBrush(Color.Parse("#FFFFFF")),
                        BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
                        BorderThickness = new Thickness(0, 1, 0, 1),
                        CornerRadius = new CornerRadius(0),
                        ClipToBounds = true,
                        Child = sp
                    }
                };
                ApplyRetainedScrollOffset(listScroll);
                control = listScroll;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Flyout":
            {
                var paneWidth = node.DoubleProp("paneWidth", 250);
                var isOpen = node.BoolProp("isOpen");
                var paneNode = node.Children.ElementAtOrDefault(0);
                var detailNode = node.Children.ElementAtOrDefault(1);
                var detail = detailNode is { Kind: not "" } ? BuildControl(detailNode) : null;
                var split = new SplitView
                {
                    OpenPaneLength = paneWidth,
                    CompactPaneLength = 0,
                    // Locked: always Overlay + shade. Never Inline (that pushes the detail).
                    DisplayMode = SplitViewDisplayMode.Overlay,
                    IsPaneOpen = isOpen,
                    UseLightDismissOverlayMode = true,
                    PaneBackground = new SolidColorBrush(Color.Parse("#FFFFFF")),
                    Pane = paneNode is { Kind: not "" } ? BuildControl(paneNode) : null,
                    Content = new Border
                    {
                        Background = new SolidColorBrush(Color.Parse("#FFFFFF")),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Stretch,
                        Child = detail
                    },
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                // Light-dismiss can fire on the same pointer release that opened the pane.
                // Arm once on closed→open; keep the flag across MVU rebuilds while still open.
                if (!isOpen)
                {
                    _flyoutWasOpen = false;
                    _flyoutDismissArmed = false;
                }
                else if (!_flyoutWasOpen)
                {
                    _flyoutDismissArmed = false;
                    Dispatcher.UIThread.Post(() => _flyoutDismissArmed = true);
                }
                _flyoutWasOpen = isOpen;
                var onDismiss = node.GetProp("onDismiss");
                if (onDismiss is not null)
                {
                    split.PaneClosing += (_, e) =>
                    {
                        if (!isOpen) return;
                        if (!_flyoutDismissArmed)
                        {
                            e.Cancel = true;
                            return;
                        }
                        Dispatcher.UIThread.Post(() => SmallSharpRuntime.CallBlock(onDismiss));
                    };
                }
                control = split;
                handlesOwnBoxStyles = true;
                break;
            }
            case "DockPanel":
            {
                if (node.BoolProp("equalChildren"))
                {
                    var eqGap = node.DoubleProp("spacing", 5);
                    var eq = new Grid
                    {
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        ColumnDefinitions = new ColumnDefinitions()
                    };
                    for (var i = 0; i < node.Children.Count; i++)
                    {
                        if (i > 0)
                            eq.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(eqGap, GridUnitType.Pixel)));
                        eq.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                    }
                    var col = 0;
                    foreach (var c in node.Children)
                    {
                        var child = BuildControl(c);
                        child.HorizontalAlignment = HorizontalAlignment.Stretch;
                        child.VerticalAlignment = VerticalAlignment.Stretch;
                        Grid.SetColumn(child, col);
                        eq.Children.Add(child);
                        col += 2;
                    }
                    control = eq;
                    break;
                }
                var lastFill = node.GetProp("lastChildFill") is not false;
                var panel = new DockPanel { LastChildFill = lastFill };
                foreach (var c in node.Children)
                {
                    var child = BuildControl(c);
                    var dockRaw = c.GetProp("dock");
                    var dockName = dockRaw is SmallSharpSymbol sym
                        ? sym.Name
                        : dockRaw?.ToString()?.TrimStart('#');
                    if (!string.IsNullOrWhiteSpace(dockName) &&
                        !dockName.Equals("fill", StringComparison.OrdinalIgnoreCase) &&
                        !dockName.Equals("center", StringComparison.OrdinalIgnoreCase))
                    {
                        var edge = dockName.ToLowerInvariant() switch
                        {
                            "top" => Dock.Top,
                            "bottom" => Dock.Bottom,
                            "left" => Dock.Left,
                            "right" => Dock.Right,
                            _ => (Dock?)null
                        };
                        if (edge is { } d)
                            DockPanel.SetDock(child, d);
                    }
                    else
                    {
                        child.HorizontalAlignment = HorizontalAlignment.Stretch;
                        child.VerticalAlignment = VerticalAlignment.Stretch;
                    }
                    panel.Children.Add(child);
                }
                control = panel;
                break;
            }
            case "Image":
            {
                var src = node.StringProp("source", "");
                var w = node.DoubleProp("width", 56);
                var h = node.DoubleProp("height", 56);
                var tint = ParseBrush(node.GetProp("tintColor") ?? node.GetProp("color"));
                Bitmap? bmp = null;
                try
                {
                    if (src.StartsWith("data:image", StringComparison.OrdinalIgnoreCase))
                    {
                        const string marker = ";base64,";
                        var idx = src.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                        if (idx >= 0)
                        {
                            var bytes = Convert.FromBase64String(src[(idx + marker.Length)..].Trim());
                            using var ms = new MemoryStream(bytes);
                            bmp = new Bitmap(ms);
                        }
                    }
                    else if (Uri.TryCreate(src, UriKind.Absolute, out var uri) &&
                        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                        !src.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
                    {
                        var bytes = new HttpClient { Timeout = TimeSpan.FromSeconds(8) }.GetByteArrayAsync(uri).GetAwaiter().GetResult();
                        using var ms = new MemoryStream(bytes);
                        bmp = new Bitmap(ms);
                    }
                    else
                    {
                        var name = System.IO.Path.GetFileName(src);
                        var candidates = new[]
                        {
                            System.IO.Path.Combine(AppContext.BaseDirectory, "Resources", name),
                            System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", name),
                            System.IO.Path.Combine(Directory.GetCurrentDirectory(), "Assets", name),
                            src
                        };
                        var path = candidates.FirstOrDefault(File.Exists);
                        if (path is not null) bmp = new Bitmap(path);
                    }
                }
                catch { /* keep placeholder */ }

                if (bmp is null)
                {
                    control = new Border
                    {
                        Width = w, Height = h,
                        Background = new SolidColorBrush(Color.Parse("#E5E5EA")),
                        Child = new TextBlock { Text = "[Image]", FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    };
                }
                else if (tint is null)
                {
                    control = new Avalonia.Controls.Image { Source = bmp, Width = w, Height = h, Stretch = Stretch.Uniform };
                }
                else
                {
                    control = new Avalonia.Controls.Shapes.Rectangle
                    {
                        Width = w, Height = h, Fill = tint,
                        OpacityMask = new ImageBrush(bmp) { Stretch = Stretch.Uniform }
                    };
                }
                handlesOwnBoxStyles = true;
                break;
            }
            case "Spacer":
            {
                var minLen = node.DoubleProp("minLength", 12);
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
            var bg = ParseBrush(node.GetProp("backgroundColor"));
            var hasPadding = node.TryGetDoubleProp("padding", out var padding);
            var hasCornerRadius = node.TryGetDoubleProp("cornerRadius", out var cornerRadius);
            if (bg is not null || hasPadding || hasCornerRadius)
            {
                var wrapper = new Border { Child = control };
                if (bg is not null) wrapper.Background = bg;
                if (hasPadding) wrapper.Padding = new Thickness(padding);
                if (hasCornerRadius) wrapper.CornerRadius = new CornerRadius(cornerRadius);
                result = wrapper;
            }
        }

        if (node.TryGetDoubleProp("width", out var width)) result.Width = width;
        if (node.TryGetDoubleProp("height", out var height)) result.Height = height;
        if (node.TryGetDoubleProp("opacity", out var opacity)) result.Opacity = Math.Clamp(opacity, 0.0, 1.0);
        if (node.GetProp("visible") is bool vis)
            result.IsVisible = vis;
        else if (node.GetProp("visible") is string visStr && bool.TryParse(visStr, out var visParsed))
            result.IsVisible = visParsed;
        return result;
    }

    private void ApplyUserAppThemeFromNode(SmallSharpWidget node)
    {
        var raw = node.StringProp("userAppTheme", "").Trim().TrimStart('#');
        if (raw.Length == 0) return;
        if (raw.Equals("dark", StringComparison.OrdinalIgnoreCase) ||
            raw.Equals("true", StringComparison.OrdinalIgnoreCase))
            _userAppThemeIsDark = true;
        else if (raw.Equals("light", StringComparison.OrdinalIgnoreCase) ||
                 raw.Equals("false", StringComparison.OrdinalIgnoreCase))
            _userAppThemeIsDark = false;
    }

    private static string ResolveAppThemeBinding(string raw, bool isDark)
    {
        raw = raw.Trim().Trim('\'', '"');
        if (!raw.Contains("AppThemeBinding", StringComparison.OrdinalIgnoreCase))
            return raw;
        string? light = null, dark = null, def = null;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
                     raw,
                     @"(Light|Dark|Default)\s*=\s*(\{[^{}]*\}|[^\{\},]+)",
                     System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            var name = m.Groups[1].Value;
            var value = m.Groups[2].Value.Trim();
            if (name.Equals("Light", StringComparison.OrdinalIgnoreCase)) light = value;
            else if (name.Equals("Dark", StringComparison.OrdinalIgnoreCase)) dark = value;
            else def = value;
        }
        var picked = isDark ? (dark ?? def ?? light) : (light ?? def ?? dark);
        if (string.IsNullOrWhiteSpace(picked)) return raw;
        picked = picked.Trim();
        if (picked.StartsWith("{StaticResource", StringComparison.OrdinalIgnoreCase) ||
            picked.StartsWith("{DynamicResource", StringComparison.OrdinalIgnoreCase))
        {
            var inner = picked.Trim('{', '}').Trim();
            var sp = inner.IndexOfAny(new[] { ' ', '\t' });
            if (sp >= 0) picked = inner[(sp + 1)..].Trim().Trim('\'', '"');
        }
        return picked;
    }

    private IBrush? ParseBrush(object? value)
    {
        if (value is null) return null;
        var raw = value is SmallSharpSymbol sym ? sym.Name : SmallSharpRuntime.AsString(value);
        if (string.IsNullOrWhiteSpace(raw)) return null;
        raw = ResolveAppThemeBinding(raw.Trim(), _userAppThemeIsDark);
        if (raw.Contains("AppThemeBinding", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("StaticResource", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("DynamicResource", StringComparison.OrdinalIgnoreCase))
            return null;
        if (string.Equals(raw, "transparent", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(raw, "clear", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(raw, "#00000000", StringComparison.OrdinalIgnoreCase))
            return Brushes.Transparent;
        if (string.Equals(raw, "Green", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#008000"));
        if (string.Equals(raw, "Red", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#FF0000"));
        if (string.Equals(raw, "Blue", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#0000FF"));
        if (Color.TryParse(raw, out var color)) return new SolidColorBrush(color);
        if (!raw.StartsWith('#') && Color.TryParse("#" + raw, out color)) return new SolidColorBrush(color);
        return null;
    }

    private static Control BuildDesktopImageVisual(string source, double width, double height)
    {
        Bitmap? bmp = null;
        try
        {
            if (source.StartsWith("data:image", StringComparison.OrdinalIgnoreCase))
            {
                const string marker = ";base64,";
                var idx = source.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    var bytes = Convert.FromBase64String(source[(idx + marker.Length)..].Trim());
                    using var ms = new MemoryStream(bytes);
                    bmp = new Bitmap(ms);
                }
            }
            else if (Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
                     (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                     !source.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
            {
                var bytes = new HttpClient { Timeout = TimeSpan.FromSeconds(8) }.GetByteArrayAsync(uri).GetAwaiter().GetResult();
                using var ms = new MemoryStream(bytes);
                bmp = new Bitmap(ms);
            }
            else if (!string.IsNullOrWhiteSpace(source))
            {
                var name = System.IO.Path.GetFileName(source);
                var candidates = new[]
                {
                    System.IO.Path.Combine(AppContext.BaseDirectory, "Resources", name),
                    System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", name),
                    System.IO.Path.Combine(Directory.GetCurrentDirectory(), "Assets", name),
                    source
                };
                var path = candidates.FirstOrDefault(File.Exists);
                if (path is not null) bmp = new Bitmap(path);
            }
        }
        catch { /* placeholder */ }

        if (bmp is null)
        {
            return new Border
            {
                Width = width,
                Height = height,
                Background = new SolidColorBrush(Color.Parse("#E5E5EA")),
                Child = new TextBlock
                {
                    Text = "[Image]",
                    FontSize = 10,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        return new Avalonia.Controls.Image
        {
            Source = bmp,
            Width = width,
            Height = height,
            Stretch = Stretch.Uniform
        };
    }

    private static CornerRadius ParseDesktopCornerRadius(object? raw, double fallback)
    {
        if (raw is null) return new CornerRadius(fallback);
        if (raw is double or float or int or long or decimal)
            return new CornerRadius(Convert.ToDouble(raw));
        var s = raw is SmallSharpSymbol sym ? sym.Name : raw.ToString() ?? "";
        s = s.Trim().Trim('\'', '"');
        if (string.IsNullOrWhiteSpace(s)) return new CornerRadius(fallback);
        var parts = s.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1 && double.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var uniform))
            return new CornerRadius(uniform);
        if (parts.Length >= 4 &&
            double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tl) &&
            double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tr) &&
            double.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var br) &&
            double.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var bl))
            return new CornerRadius(tl, tr, br, bl);
        return new CornerRadius(fallback);
    }

    private static bool IsTransparentBrush(IBrush brush)
        => brush is SolidColorBrush scb && scb.Color.A < 8;

    /// <summary>
    /// Fluent TextBox swaps Background on :pointerover/:focus. Keep the TalkDSL surface only.
    /// Do not use Nesting() styles here — they throw without a parent selector and break MVU.
    /// </summary>
    private static void PinTextFieldSurface(TextBox tb, IBrush surface)
    {
        tb.Background = surface;
        void Reassert(object? _, EventArgs __) => tb.Background = surface;
        tb.PointerEntered += Reassert;
        tb.PointerExited += Reassert;
        tb.GotFocus += Reassert;
        tb.LostFocus += Reassert;
    }

    private void RegisterTextFieldFocusKey(TextBox tb, SmallSharpWidget node)
    {
        var key = node.StringProp("focusKey", "").Trim().TrimStart('#');
        if (key.Length == 0) return;
        tb.Tag = key;
        _textFieldsByFocusKey[key] = tb;
    }

    private void FocusTextFieldByKey(string key)
    {
        key = key.Trim().TrimStart('#');
        if (key.Length == 0) return;
        _forceFocusKey = key;
        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosed) return;
            if (!_textFieldsByFocusKey.TryGetValue(key, out var nextTb))
                return;
            nextTb.Focus();
            var len = nextTb.Text?.Length ?? 0;
            nextTb.CaretIndex = len;
            nextTb.SelectionStart = len;
            nextTb.SelectionEnd = len;
            _forceFocusKey = null;
        }, DispatcherPriority.Input);
    }

    private static IBrush DarkenBrush(IBrush brush, double amount)
    {
        if (brush is not SolidColorBrush scb) return brush;
        var c = scb.Color;
        byte Darken(byte channel) => (byte)Math.Clamp((int)(channel * (1.0 - amount)), 0, 255);
        return new SolidColorBrush(Color.FromArgb(c.A, Darken(c.R), Darken(c.G), Darken(c.B)));
    }

    private static void ApplyStackAlignment(StackPanel sp, SmallSharpWidget node, bool isVertical)
    {
        var raw = node.GetProp("alignment") is SmallSharpSymbol sym
            ? sym.Name
            : node.GetProp("alignment")?.ToString()?.TrimStart('#');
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
}
