using System.Diagnostics;
using System.Text;
using System.Text.Json;
using St2Native.Core.Interpreter;

namespace SmalltalkBrowser;

/// <summary>
/// Live Avalonia host for <c>SpeechToText startLocale:onDevice:</c> — runs the macOS
/// <c>LiveSpeechHelper</c> (SFSpeechRecognizer) and streams partial/final results.
/// </summary>
internal sealed class LiveSpeechToTextHost : IDisposable
{
    private readonly object _gate = new();
    private Process? _process;
    private bool _stopRequested;

    public async Task<string> ListenAsync(
        string locale,
        bool onDevice,
        Action<string> onPartial,
        CancellationToken ct)
    {
        var helper = ResolveHelperPath();
        if (helper is null)
        {
            throw new StTaskException(
                "SpeechToText helper is missing. Build SmalltalkBrowser on macOS so LiveSpeechHelper is compiled.");
        }

        if (!OperatingSystem.IsMacOS())
        {
            throw new StTaskException("SpeechToText is only available on macOS Live right now.");
        }

        lock (_gate)
        {
            if (_process is { HasExited: false })
                throw new StTaskException("Speech recognition is already running.");
            _stopRequested = false;
        }

        var psi = new ProcessStartInfo
        {
            FileName = helper,
            Arguments = $"--locale {EscapeArg(locale)} --on-device {(onDevice ? "true" : "false")}",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var finalTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var lastPartial = "";

        void TrySetFinal(string text)
        {
            finalTcs.TrySetResult(text ?? "");
        }

        void TrySetError(string message)
        {
            finalTcs.TrySetException(new StTaskException(message));
        }

        process.OutputDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            if (!TryParseLine(e.Data, out var type, out var text)) return;

            switch (type)
            {
                case "partial":
                    lastPartial = text;
                    try { onPartial(text); } catch { /* host dispatch best-effort */ }
                    break;
                case "final":
                    lastPartial = text;
                    TrySetFinal(text);
                    break;
                case "error":
                    TrySetError(string.IsNullOrWhiteSpace(text) ? "Speech recognition failed" : text);
                    break;
                case "state":
                    break;
            }
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                Debug.WriteLine("[LiveSpeechHelper] " + e.Data);
        };

        process.Exited += (_, _) =>
        {
            if (!finalTcs.Task.IsCompleted)
            {
                if (_stopRequested)
                    TrySetFinal(lastPartial);
                else
                    TrySetError("Speech recognition ended unexpectedly");
            }
        };

        if (!process.Start())
            throw new StTaskException("Failed to start SpeechToText helper.");

        lock (_gate) { _process = process; }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await using var reg = ct.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch { /* ignore */ }
            finalTcs.TrySetCanceled(ct);
        });

        try
        {
            return await finalTcs.Task.ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_process, process))
                    _process = null;
            }

            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch { /* ignore */ }

            try { process.Dispose(); } catch { /* ignore */ }
        }
    }

    public void RequestStop()
    {
        Process? process;
        lock (_gate)
        {
            _stopRequested = true;
            process = _process;
        }

        if (process is null || process.HasExited) return;

        try
        {
            process.StandardInput.WriteLine("stop");
            process.StandardInput.Flush();
        }
        catch
        {
            try { process.Kill(entireProcessTree: true); } catch { /* ignore */ }
        }
    }

    public void Dispose()
    {
        RequestStop();
        Process? process;
        lock (_gate)
        {
            process = _process;
            _process = null;
        }

        try
        {
            if (process is { HasExited: false })
                process.Kill(entireProcessTree: true);
        }
        catch { /* ignore */ }
    }

    private static string? ResolveHelperPath()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "LiveSpeechHelper"),
            Path.Combine(baseDir, "Native", "LiveSpeechHelper", "LiveSpeechHelper"),
            Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Native", "LiveSpeechHelper", "LiveSpeechHelper")),
        };

        foreach (var path in candidates)
        {
            if (File.Exists(path))
                return path;
        }

        return null;
    }

    private static string EscapeArg(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "en-US";
        // Locales are culture ids; keep conservative.
        var cleaned = new StringBuilder(value.Length);
        foreach (var ch in value.Trim())
        {
            if (char.IsLetterOrDigit(ch) || ch is '-' or '_')
                cleaned.Append(ch);
        }
        return cleaned.Length == 0 ? "en-US" : cleaned.ToString();
    }

    private static bool TryParseLine(string line, out string type, out string text)
    {
        type = "";
        text = "";
        try
        {
            using var doc = JsonDocument.Parse(line);
            if (!doc.RootElement.TryGetProperty("type", out var typeEl))
                return false;
            type = typeEl.GetString() ?? "";
            text = doc.RootElement.TryGetProperty("text", out var textEl)
                ? textEl.GetString() ?? ""
                : "";
            return type.Length > 0;
        }
        catch
        {
            return false;
        }
    }
}
