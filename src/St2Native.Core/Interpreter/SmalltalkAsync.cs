using System.Net.Http;
using System.Text;

namespace St2Native.Core.Interpreter;

/// <summary>
/// Exception carrying a Smalltalk rejection value from an <see cref="StTask"/>.
/// </summary>
public sealed class StTaskException : Exception
{
    public object? ErrorValue { get; }

    public StTaskException(object? errorValue)
        : base(FormatErrorMessage(errorValue))
    {
        ErrorValue = errorValue;
    }

    public static string FormatErrorMessage(object? errorValue) => errorValue switch
    {
        null => "Task failed",
        string s => s,
        StSymbol sym => sym.Name,
        Exception ex => ex.Message,
        _ => SmalltalkInterpreter.FormatValue(errorValue)
    };
}

/// <summary>
/// First-class uncolored async handle in the Smalltalk interpreter.
/// </summary>
public sealed class StTask
{
    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    public Task<object?> InnerTask { get; }
    public CancellationTokenSource Cts { get; }
    public string Label { get; }
    public string? OriginSummary { get; }

    internal StTask(Task<object?> innerTask, CancellationTokenSource cts, string label = "Task", string? originSummary = null)
    {
        InnerTask = innerTask;
        Cts = cts;
        Label = label;
        OriginSummary = originSummary;
    }

    public bool IsCompleted => InnerTask.IsCompleted;
    public bool IsCancelled => Cts.IsCancellationRequested || InnerTask.IsCanceled;

    public static StTask Resolved(object? value)
        => new(Task.FromResult(value), new CancellationTokenSource(), "Task resolved");

    public static StTask Rejected(object? error)
        => new(Task.FromException<object?>(new StTaskException(error)), new CancellationTokenSource(), "Task rejected");

    public static StTask Delay(int milliseconds, CancellationToken externalToken = default)
    {
        var cts = externalToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(externalToken)
            : new CancellationTokenSource();
        var delayMs = Math.Max(0, milliseconds);
        var task = RunDelayAsync(delayMs, cts.Token);
        return new StTask(task, cts, $"Task delay: {delayMs}");
    }

    private static async Task<object?> RunDelayAsync(int delayMs, CancellationToken ct)
    {
        await Task.Delay(delayMs, ct).ConfigureAwait(false);
        return null;
    }

    public static StTask Run(StBlock block, SmalltalkInterpreter interpreter, string? originSummary = null, CancellationToken externalToken = default)
    {
        var cts = externalToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(externalToken)
            : new CancellationTokenSource();
        var origin = originSummary ?? interpreter.Debugger.CaptureOriginSummary();
        var task = Task.Run<object?>(() =>
        {
            using (interpreter.Debugger.BeginAsyncContext("Task run:", origin))
            using (interpreter.Debugger.BindCancellation(cts.Token))
            {
                cts.Token.ThrowIfCancellationRequested();
                try
                {
                    return block.Value();
                }
                catch (SmalltalkInterpreter.NonLocalReturn)
                {
                    throw new InvalidOperationException("Non-local return (^) cannot escape an async Task block.");
                }
            }
        }, cts.Token);

        return new StTask(task, cts, "Task run:", origin);
    }

    /// <summary>Hands <paramref name="url"/> to the OS (browser, skype:, mailto:, …); resolves true once launched.</summary>
    public static StTask OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out _))
            return Rejected($"Invalid URL: {url}");
        try
        {
            using var process = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            return Resolved(true);
        }
        catch (Exception ex)
        {
            return Rejected(ex.Message);
        }
    }

    public static StTask HttpGet(string url, string? originSummary = null, CancellationToken externalToken = default)
    {
        var cts = externalToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(externalToken)
            : new CancellationTokenSource();

        var task = RunHttpGetAsync(url, cts.Token);
        return new StTask(task, cts, $"Http get: {url}", originSummary);
    }

    /// <summary>
    /// HTTP GET returning a Base64 string of the response body (MAUI <c>GetByteArrayAsync</c> stand-in).
    /// </summary>
    public static StTask HttpPost(string url, object? headers, string body, string? originSummary = null, CancellationToken externalToken = default)
    {
        var cts = externalToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(externalToken)
            : new CancellationTokenSource();

        var task = RunHttpPostAsync(url, headers, body, cts.Token);
        return new StTask(task, cts, $"Http post: {url}", originSummary);
    }

    public static StTask HttpGetBytes(string url, string? originSummary = null, CancellationToken externalToken = default)
    {
        var cts = externalToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(externalToken)
            : new CancellationTokenSource();

        var task = RunHttpGetBytesAsync(url, cts.Token);
        return new StTask(task, cts, $"Http getBytes: {url}", originSummary);
    }

    /// <summary>
    /// Host registers a UI-thread folder picker (Avalonia <c>StorageProvider.OpenFolderPickerAsync</c>).
    /// Returns <c>(ok, name, path, error)</c>; <c>ok=false</c> becomes a rejected task.
    /// </summary>
    public static Func<string?, CancellationToken, Task<(bool Ok, string Name, string Path, string? Error)>>?
        FolderPickAsyncHost { get; set; }

    /// <summary>
    /// CommunityToolkit-style folder pick. <paramref name="initialPathOrHint"/> may be an absolute
    /// path, <c>userProfile</c>, <c>DCIM</c>, or empty for the default location.
    /// Success value is a dictionary <c>#{ #name -> …. #path -> … }</c>.
    /// </summary>
    public static StTask FolderPick(string? initialPathOrHint = null, string? originSummary = null, CancellationToken externalToken = default)
    {
        var cts = externalToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(externalToken)
            : new CancellationTokenSource();

        var task = RunFolderPickAsync(initialPathOrHint, cts.Token);
        return new StTask(task, cts, $"FolderPicker pick: {initialPathOrHint ?? "(default)"}", originSummary);
    }

    private static async Task<object?> RunFolderPickAsync(string? initialPathOrHint, CancellationToken ct)
    {
        var host = FolderPickAsyncHost;
        if (host is null)
            throw new StTaskException("FolderPicker is not available on this host.");

        var (ok, name, path, error) = await host(initialPathOrHint, ct).ConfigureAwait(false);
        if (!ok)
            throw new StTaskException(string.IsNullOrWhiteSpace(error) ? "Folder is not picked" : error);

        return new Dictionary<object, object?>
        {
            [new StSymbol("name")] = name,
            [new StSymbol("path")] = path
        };
    }

    /// <summary>Match MAUI sample <c>CountFiles</c> — file count or a scoped-storage / error message.</summary>
    public static string CountFilesInFolder(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return "not available";
        try
        {
            return Directory.EnumerateFiles(folderPath).Count().ToString();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"not available, {e.Message}";
        }
    }

    /// <summary>
    /// Host registers speech recognition. Arguments: locale, on-device, partial callback, cancellation.
    /// Resolves to the final transcript string.
    /// </summary>
    public static Func<string, bool, Action<string>, CancellationToken, Task<string>>?
        SpeechListenAsyncHost { get; set; }

    /// <summary>Host graceful-stop for the active speech session (end audio → final result).</summary>
    public static Action? SpeechStopHost { get; set; }

    /// <summary>
    /// Optional Live sink for partial transcripts (dispatches <c>#speechPartial</c> into MVU).
    /// </summary>
    public static Action<string>? SpeechPartialSink { get; set; }

    /// <summary>
    /// CommunityToolkit-style speech recognition. <paramref name="onDevice"/> maps to offline STT.
    /// Success value is the final transcript string.
    /// </summary>
    public static StTask SpeechListen(string? locale, bool onDevice, string? originSummary = null, CancellationToken externalToken = default)
    {
        var culture = string.IsNullOrWhiteSpace(locale) ? "en-US" : locale.Trim();
        var cts = externalToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(externalToken)
            : new CancellationTokenSource();

        var task = RunSpeechListenAsync(culture, onDevice, cts.Token);
        return new StTask(task, cts, $"SpeechToText startLocale: {culture} onDevice: {onDevice}", originSummary);
    }

    public static void SpeechStop() => SpeechStopHost?.Invoke();

    private static async Task<object?> RunSpeechListenAsync(string locale, bool onDevice, CancellationToken ct)
    {
        var host = SpeechListenAsyncHost;
        if (host is null)
            throw new StTaskException("SpeechToText is not available on this host.");

        void OnPartial(string text)
        {
            try { SpeechPartialSink?.Invoke(text); }
            catch { /* best-effort */ }
        }

        var finalText = await host(locale, onDevice, OnPartial, ct).ConfigureAwait(false);
        return finalText ?? "";
    }

    /// <summary>Host TTS (macOS <c>say</c> / platform speak).</summary>
    public static Func<string, string?, CancellationToken, Task>? SpeakAsyncHost { get; set; }

    public static StTask Speak(string? text, string? locale = null, string? originSummary = null, CancellationToken externalToken = default)
    {
        var spoken = text ?? "";
        var cts = externalToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(externalToken)
            : new CancellationTokenSource();

        var task = RunSpeakAsync(spoken, locale, cts.Token);
        return new StTask(task, cts, $"TextToSpeech speak: {Truncate(spoken, 40)}", originSummary);
    }

    private static async Task<object?> RunSpeakAsync(string text, string? locale, CancellationToken ct)
    {
        var host = SpeakAsyncHost;
        if (host is null)
            throw new StTaskException("TextToSpeech is not available on this host.");

        await host(text, locale, ct).ConfigureAwait(false);
        return text;
    }

    private static string Truncate(string value, int max)
        => value.Length <= max ? value : value[..max] + "…";

    private static async Task<object?> RunHttpGetAsync(string url, CancellationToken ct)
    {
        using var response = await SharedHttpClient.GetAsync(url, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new StTaskException($"HTTP {(int)response.StatusCode} {response.ReasonPhrase} ({url})");
        }
        return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    private static readonly HttpClient PostHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(90)
    };

    private static async Task<object?> RunHttpPostAsync(string url, object? headers, string body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(body ?? "", Encoding.UTF8, "application/json")
        };
        if (headers is System.Collections.IDictionary dict)
        {
            foreach (System.Collections.DictionaryEntry entry in dict)
            {
                var name = HeaderName(entry.Key);
                if (name.Length == 0 || name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                    continue;
                request.Headers.TryAddWithoutValidation(name, entry.Value?.ToString() ?? "");
            }
        }

        using var response = await PostHttpClient.SendAsync(request, ct).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new StTaskException($"HTTP {(int)response.StatusCode} {text}");
        return text;
    }

    private static string HeaderName(object? key)
    {
        var name = key switch
        {
            StSymbol symbol => symbol.Name,
            _ => key?.ToString() ?? ""
        };
        return name.StartsWith('#') ? name[1..] : name;
    }

    private static async Task<object?> RunHttpGetBytesAsync(string url, CancellationToken ct)
    {
        using var response = await SharedHttpClient.GetAsync(url, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new StTaskException($"HTTP {(int)response.StatusCode} {response.ReasonPhrase} ({url})");
        }
        var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        return Convert.ToBase64String(bytes);
    }

    public static StTask All(IEnumerable<object?> items, CancellationToken externalToken = default)
    {
        var cts = externalToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(externalToken)
            : new CancellationTokenSource();

        var list = items.ToList();
        var tasks = list.Select(item => item is StTask st ? st.InnerTask : Task.FromResult(item)).ToArray();

        var allTask = RunAllAsync(tasks, cts.Token);
        return new StTask(allTask, cts, "Task all:");
    }

    private static async Task<object?> RunAllAsync(Task<object?>[] tasks, CancellationToken ct)
    {
        var results = await Task.WhenAll(tasks).WaitAsync(ct).ConfigureAwait(false);
        return results.ToList<object?>();
    }

    public StTask Then(StBlock block, SmalltalkInterpreter interpreter)
    {
        var childCts = CancellationTokenSource.CreateLinkedTokenSource(Cts.Token);
        var origin = OriginSummary ?? interpreter.Debugger.CaptureOriginSummary();
        var nextTask = RunThenAsync(InnerTask, block, interpreter, origin, childCts.Token);
        return new StTask(nextTask, childCts, $"{Label} -> then:", origin);
    }

    private static async Task<object?> RunThenAsync(
        Task<object?> antecedent,
        StBlock block,
        SmalltalkInterpreter interpreter,
        string? origin,
        CancellationToken ct)
    {
        var value = await antecedent.WaitAsync(ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();

        object? next;
        using (interpreter.Debugger.BeginAsyncContext("Task then:", origin))
        using (interpreter.Debugger.BindCancellation(ct))
        {
            try
            {
                next = block.Value(value);
            }
            catch (SmalltalkInterpreter.NonLocalReturn)
            {
                throw new InvalidOperationException("Non-local return (^) cannot escape an async Task then: block.");
            }
        }

        if (next is StTask nested)
            return await nested.InnerTask.WaitAsync(ct).ConfigureAwait(false);

        return next;
    }

    public StTask Catch(StBlock errorBlock, SmalltalkInterpreter interpreter)
    {
        var childCts = CancellationTokenSource.CreateLinkedTokenSource(Cts.Token);
        var origin = OriginSummary ?? interpreter.Debugger.CaptureOriginSummary();
        var nextTask = RunCatchAsync(InnerTask, errorBlock, interpreter, origin, childCts.Token);
        return new StTask(nextTask, childCts, $"{Label} -> catch:", origin);
    }

    private static async Task<object?> RunCatchAsync(
        Task<object?> antecedent,
        StBlock errorBlock,
        SmalltalkInterpreter interpreter,
        string? origin,
        CancellationToken ct)
    {
        try
        {
            return await antecedent.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (DebugAbortedException)
        {
            throw;
        }
        catch (Exception ex)
        {
            ct.ThrowIfCancellationRequested();
            var errPayload = UnwrapError(ex);
            object? recovered;
            using (interpreter.Debugger.BeginAsyncContext("Task catch:", origin))
            using (interpreter.Debugger.BindCancellation(ct))
            {
                try
                {
                    recovered = errorBlock.Value(errPayload);
                }
                catch (SmalltalkInterpreter.NonLocalReturn)
                {
                    throw new InvalidOperationException("Non-local return (^) cannot escape an async Task catch: block.");
                }
            }

            if (recovered is StTask nested)
                return await nested.InnerTask.WaitAsync(ct).ConfigureAwait(false);

            return recovered;
        }
    }

    public StTask Finally(StBlock cleanupBlock, SmalltalkInterpreter interpreter)
    {
        var childCts = CancellationTokenSource.CreateLinkedTokenSource(Cts.Token);
        var origin = OriginSummary ?? interpreter.Debugger.CaptureOriginSummary();
        var nextTask = RunFinallyAsync(InnerTask, cleanupBlock, interpreter, origin, childCts.Token);
        return new StTask(nextTask, childCts, $"{Label} -> finally:", origin);
    }

    private static async Task<object?> RunFinallyAsync(
        Task<object?> antecedent,
        StBlock cleanupBlock,
        SmalltalkInterpreter interpreter,
        string? origin,
        CancellationToken ct)
    {
        try
        {
            return await antecedent.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            using (interpreter.Debugger.BeginAsyncContext("Task finally:", origin))
            {
                try
                {
                    cleanupBlock.Value();
                }
                catch (SmalltalkInterpreter.NonLocalReturn)
                {
                    throw new InvalidOperationException("Non-local return (^) cannot escape an async Task finally: block.");
                }
            }
        }
    }

    public void Cancel()
    {
        try { Cts.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public object? Await(SmalltalkInterpreter interpreter)
    {
        if (interpreter.IsInPureMvuPhase(out var phaseName))
            throw new InvalidOperationException($"Task>>await cannot be called inside {phaseName}. Return `model withCmd: (task toCmdOnSuccess: ... onError: ...)` instead.");

        try
        {
            return InnerTask.GetAwaiter().GetResult();
        }
        catch (StTaskException ex)
        {
            throw new InvalidOperationException(ex.Message, ex);
        }
    }

    public StCmd ToCmd(string? key, StBlock? onSuccess, StBlock? onError)
        => StCmd.FromTask(this, key, onSuccess, onError);

    public static object? UnwrapError(Exception ex)
    {
        var current = ex is AggregateException agg && agg.InnerExceptions.Count == 1
            ? agg.InnerExceptions[0]
            : ex;

        return current is StTaskException stEx
            ? (stEx.ErrorValue ?? stEx.Message)
            : current.Message;
    }

    public override string ToString()
    {
        var status = InnerTask.Status switch
        {
            TaskStatus.RanToCompletion => "resolved",
            TaskStatus.Faulted => "rejected",
            TaskStatus.Canceled => "cancelled",
            _ => "pending"
        };
        return $"a Task({status})";
    }
}

public enum StCmdKind
{
    None,
    OfMsg,
    Delay,
    Batch,
    Cancel,
    RunTask,
    RunBlock,
    /// <summary>Host chrome: play a registered widget animation by key (AnimationBehavior AnimateCommand).</summary>
    Animate,
    /// <summary>Host chrome: swipe a keyed carousel/ScrollView to a Position (same path as a finger swipe).</summary>
    Swipe
}

/// <summary>
/// Declarative MVU side-effect descriptor.
/// </summary>
public sealed class StCmd
{
    public static readonly StCmd None = new(StCmdKind.None);

    public StCmdKind Kind { get; }
    public object? Message { get; }
    public int DelayMs { get; }
    public string? Key { get; }
    public IReadOnlyList<StCmd> Commands { get; }
    public StTask? Task { get; }
    public StBlock? WorkBlock { get; }
    public string? OriginSummary { get; }
    public StBlock? OnSuccess { get; }
    public StBlock? OnError { get; }

    private StCmd(
        StCmdKind kind,
        object? message = null,
        int delayMs = 0,
        string? key = null,
        IReadOnlyList<StCmd>? commands = null,
        StTask? task = null,
        StBlock? workBlock = null,
        string? originSummary = null,
        StBlock? onSuccess = null,
        StBlock? onError = null)
    {
        Kind = kind;
        Message = message;
        DelayMs = delayMs;
        Key = key;
        Commands = commands ?? Array.Empty<StCmd>();
        Task = task;
        WorkBlock = workBlock;
        OriginSummary = originSummary;
        OnSuccess = onSuccess;
        OnError = onError;
    }

    public static StCmd OfMsg(object? msg) => new(StCmdKind.OfMsg, message: msg);

    public static StCmd Delay(int milliseconds, object? msg, string? key = null)
        => new(StCmdKind.Delay, message: msg, delayMs: Math.Max(0, milliseconds), key: key);

    public static StCmd Batch(IEnumerable<object?> items)
    {
        var cmds = items.OfType<StCmd>().Where(c => c.Kind != StCmdKind.None).ToList();
        return cmds.Count == 0 ? None : new StCmd(StCmdKind.Batch, commands: cmds);
    }

    public static StCmd Cancel(string key) => new(StCmdKind.Cancel, key: key);

    public static StCmd FromTask(StTask task, string? key, StBlock? onSuccess, StBlock? onError)
        => new(StCmdKind.RunTask, key: key, task: task, onSuccess: onSuccess, onError: onError);

    public static StCmd Run(StBlock workBlock, string? key, StBlock? onSuccess, StBlock? onError, string? originSummary = null)
        => new(StCmdKind.RunBlock, key: key, workBlock: workBlock, originSummary: originSummary, onSuccess: onSuccess, onError: onError);

    /// <summary>Ask the Live/native host to play the animation registered under <paramref name="animationKey"/>.</summary>
    public static StCmd Animate(string animationKey)
        => new(StCmdKind.Animate, key: string.IsNullOrWhiteSpace(animationKey) ? null : animationKey);

    /// <summary>
    /// Ask the host to swipe the ScrollView registered under <paramref name="animationKey"/>
    /// to <paramref name="position"/> (IndicatorView dot / carousel Position) — same Offset
    /// scrub path as a finger swipe.
    /// </summary>
    public static StCmd Swipe(string animationKey, object? position)
        => new(StCmdKind.Swipe,
            key: string.IsNullOrWhiteSpace(animationKey) ? null : animationKey,
            message: position);

    public override string ToString() => Kind switch
    {
        StCmdKind.None => "Cmd none",
        StCmdKind.OfMsg => $"Cmd ofMsg: {SmalltalkInterpreter.FormatValue(Message)}",
        StCmdKind.Delay => Key is null
            ? $"Cmd delay: {DelayMs} msg: {SmalltalkInterpreter.FormatValue(Message)}"
            : $"Cmd delay: {DelayMs} key: #{Key} msg: {SmalltalkInterpreter.FormatValue(Message)}",
        StCmdKind.Batch => $"Cmd batch: ({Commands.Count})",
        StCmdKind.Cancel => $"Cmd cancel: #{Key}",
        StCmdKind.RunTask => Key is null ? "Cmd task" : $"Cmd task(#{Key})",
        StCmdKind.RunBlock => Key is null ? "Cmd run" : $"Cmd run(#{Key})",
        StCmdKind.Animate => $"Cmd animate: #{Key}",
        StCmdKind.Swipe => $"Cmd swipe: #{Key} to: {SmalltalkInterpreter.FormatValue(Message)}",
        _ => "Cmd"
    };
}

/// <summary>
/// Immutable pair of next MVU model and associated <see cref="StCmd"/>.
/// </summary>
public sealed record StTransition(object? Model, StCmd Command)
{
    public static (object? Model, StCmd Command) Unwrap(object? value)
        => value is StTransition transition
            ? (transition.Model, transition.Command)
            : (value, StCmd.None);

    public override string ToString()
        => $"Transition({SmalltalkInterpreter.FormatValue(Model)}, {Command})";
}
