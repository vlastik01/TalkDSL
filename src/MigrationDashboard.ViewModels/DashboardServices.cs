using System.Diagnostics;
using SmalltalkBrowser.Deploy;

namespace MigrationDashboard.ViewModels;

/// <summary>UI-host operations the view model needs; the Avalonia app implements them, tests fake them.</summary>
public interface IDashboardHost
{
    Task SetClipboardTextAsync(string text);
    void OpenFile(string path);

    /// <summary>Runs <paramref name="action"/> on the UI thread (process output arrives on background threads).</summary>
    void Post(Action action);
}

public interface IDeviceProvider
{
    IReadOnlyList<DeployDevice> ListDevices(DeployTargetOs os);
}

public interface IProcessRunner
{
    /// <summary>Runs a process, reporting each output line; returns the exit code.</summary>
    Task<int> RunAsync(string fileName, string arguments, string workingDirectory, Action<string> onLine, CancellationToken cancellationToken);
}

public sealed class DeviceDiscoveryProvider : IDeviceProvider
{
    public IReadOnlyList<DeployDevice> ListDevices(DeployTargetOs os) => DeviceDiscovery.ListDevices(os);
}

public sealed class ProcessRunner : IProcessRunner
{
    public async Task<int> RunAsync(string fileName, string arguments, string workingDirectory, Action<string> onLine, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo(fileName, arguments)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // A reused MSBuild node keeps the redirected pipes open after the build finishes.
        psi.Environment["MSBUILDDISABLENODEREUSE"] = "1";

        using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) onLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) onLine(e.Data); };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
        return process.ExitCode;
    }
}
