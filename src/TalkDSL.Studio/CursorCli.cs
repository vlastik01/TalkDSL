using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace TalkDSL.Studio;

/// <summary>Talks to the local Cursor CLI so the property sheet can use the signed-in Cursor account.</summary>
public static class CursorCli
{
    public static string? FindAgent()
    {
        foreach (var candidate in Candidates())
        {
            if (File.Exists(candidate))
                return candidate;
        }
        return FindOnPath("agent") ?? FindOnPath("cursor-agent");
    }

    public static async Task<bool> IsLoggedInAsync(CancellationToken cancellationToken = default)
    {
        var (exit, stdout, _) = await RunAsync(["status"], null, TimeSpan.FromSeconds(15), cancellationToken)
            .ConfigureAwait(false);
        return exit == 0 && stdout.Contains("Logged in", StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        var (exit, stdout, _) = await RunAsync(["models"], null, TimeSpan.FromSeconds(20), cancellationToken)
            .ConfigureAwait(false);
        if (exit != 0)
            return ["auto"];
        var models = new List<string>();
        foreach (var line in stdout.Split('\n'))
        {
            var trimmed = line.Trim();
            var dash = trimmed.IndexOf(" - ", StringComparison.Ordinal);
            if (dash <= 0)
                continue;
            var id = trimmed[..dash].Trim();
            if (id.Length > 0 && !models.Contains(id, StringComparer.Ordinal))
                models.Add(id);
        }
        return models.Count == 0 ? ["auto"] : models;
    }

    public static async Task<(string Result, string? SessionId)> AskAsync(
        string prompt,
        string model,
        string workspace,
        string? sessionId,
        CancellationToken cancellationToken = default)
    {
        var args = new List<string>
        {
            "-p",
            "--mode", "ask",
            "--output-format", "json",
            "--trust",
            "--model", string.IsNullOrWhiteSpace(model) ? "auto" : model,
            "--workspace", workspace
        };
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            args.Add("--resume");
            args.Add(sessionId);
        }
        args.Add(prompt);

        var (exit, stdout, stderr) = await RunAsync(args, workspace, TimeSpan.FromSeconds(120), cancellationToken)
            .ConfigureAwait(false);
        if (exit != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(stderr) ? stdout.Trim() : stderr.Trim());

        var json = FirstJsonObject(stdout);
        if (json is null)
            return (stdout.Trim(), sessionId);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var result = root.TryGetProperty("result", out var r) ? r.GetString() ?? "" : stdout.Trim();
        var sid = root.TryGetProperty("session_id", out var s) ? s.GetString() : sessionId;
        return (result, sid);
    }

    private static async Task<(int Exit, string Stdout, string Stderr)> RunAsync(
        IReadOnlyList<string> args,
        string? cwd,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var exe = FindAgent() ?? throw new InvalidOperationException(
            "Cursor CLI was not found. Install Cursor, then run `agent login`.");
        var start = new ProcessStartInfo
        {
            FileName = exe,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        if (!string.IsNullOrWhiteSpace(cwd) && Directory.Exists(cwd))
            start.WorkingDirectory = cwd;
        foreach (var arg in args)
            start.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = start };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) stdout.AppendLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) stderr.AppendLine(e.Data); };
        if (!process.Start())
            throw new InvalidOperationException("Could not start the Cursor CLI.");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* already gone */ }
            throw new TimeoutException("Cursor took too long to answer.");
        }
        return (process.ExitCode, stdout.ToString(), stderr.ToString());
    }

    private static IEnumerable<string> Candidates()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Path.Combine(home, ".local", "bin", "agent");
        yield return Path.Combine(home, ".local", "bin", "cursor-agent");
        yield return "/usr/local/bin/agent";
        yield return "/opt/homebrew/bin/agent";
    }

    private static string? FindOnPath(string name)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir, name);
            if (File.Exists(candidate))
                return candidate;
        }
        return null;
    }

    private static string? FirstJsonObject(string stdout)
    {
        foreach (var line in stdout.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith('{') && trimmed.EndsWith('}'))
                return trimmed;
        }
        var start = stdout.IndexOf('{');
        var end = stdout.LastIndexOf('}');
        return start >= 0 && end > start ? stdout[start..(end + 1)] : null;
    }
}
