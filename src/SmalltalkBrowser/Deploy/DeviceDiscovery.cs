using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SmalltalkBrowser.Deploy;

public static class DeviceDiscovery
{
    public static IReadOnlyList<DeployDevice> ListDevices(DeployTargetOs os) => os switch
    {
        DeployTargetOs.Android => ListAndroidDevices(),
        DeployTargetOs.iOS => ListIosDevices(),
        DeployTargetOs.Mac => ListMacDevices(),
        DeployTargetOs.Windows => ListWindowsDevices(),
        _ => Array.Empty<DeployDevice>()
    };

    private static IReadOnlyList<DeployDevice> ListMacDevices()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return Array.Empty<DeployDevice>();
        return new[]
        {
            new DeployDevice(DeployTargetOs.Mac, "local", "This Mac", IsOnline: true)
        };
    }

    private static IReadOnlyList<DeployDevice> ListWindowsDevices()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return Array.Empty<DeployDevice>();
        return new[]
        {
            new DeployDevice(DeployTargetOs.Windows, "local", "This PC", IsOnline: true)
        };
    }

    private static IReadOnlyList<DeployDevice> ListAndroidDevices()
    {
        var adb = ResolveAdbPath();
        if (adb is null)
            return Array.Empty<DeployDevice>();

        var output = RunCapture(adb, "devices -l");
        if (string.IsNullOrWhiteSpace(output))
            return Array.Empty<DeployDevice>();

        var devices = new List<DeployDevice>();
        foreach (var raw in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase))
                continue;
            var parts = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
                continue;
            var serial = parts[0];
            var state = parts[1];
            var online = string.Equals(state, "device", StringComparison.OrdinalIgnoreCase);
            var model = ExtractAdbProp(raw, "model:") ?? serial;
            var product = ExtractAdbProp(raw, "product:");
            var label = product is null ? $"{model} ({serial})" : $"{model} · {product} ({serial})";
            if (!online)
                label = $"{label} [{state}]";
            devices.Add(new DeployDevice(DeployTargetOs.Android, serial, label, online));
        }

        return devices;
    }

    private static IReadOnlyList<DeployDevice> ListIosDevices()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return Array.Empty<DeployDevice>();

        // Prefer modern CoreDevice listing (file output — stdout table is human-only).
        var tmp = Path.Combine(Path.GetTempPath(), $"ss-ios-devices-{Guid.NewGuid():N}.json");
        try
        {
            RunCapture("xcrun", $"devicectl list devices --json-output \"{tmp}\"");
            if (File.Exists(tmp))
            {
                var json = File.ReadAllText(tmp);
                var devices = ParseDevicectlJson(json);
                if (devices.Count > 0)
                    return devices;
            }
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* ignore */ }
        }

        var xctrace = RunCapture("xcrun", "xctrace list devices");
        return ParseXctraceDevices(xctrace);
    }

    private static List<DeployDevice> ParseDevicectlJson(string json)
    {
        var devices = new List<DeployDevice>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("result", out var result)
                || !result.TryGetProperty("devices", out var arr)
                || arr.ValueKind != JsonValueKind.Array)
                return devices;

            foreach (var item in arr.EnumerateArray())
            {
                var id = item.TryGetProperty("identifier", out var idEl) ? idEl.GetString() : null;
                if (string.IsNullOrWhiteSpace(id) || id.Length < 8)
                    continue;

                var name = "iOS Device";
                var boot = "";
                if (item.TryGetProperty("deviceProperties", out var dp))
                {
                    if (dp.TryGetProperty("name", out var n))
                        name = n.GetString() ?? name;
                    if (dp.TryGetProperty("bootState", out var bootEl))
                        boot = bootEl.GetString() ?? "";
                }

                var reality = "";
                if (item.TryGetProperty("hardwareProperties", out var hw))
                {
                    if (hw.TryGetProperty("reality", out var r))
                        reality = r.GetString() ?? "";
                    // Prefer UDID when present for install/destination.
                    if (hw.TryGetProperty("udid", out var udidEl))
                    {
                        var udid = udidEl.GetString();
                        if (!string.IsNullOrWhiteSpace(udid))
                            id = udid;
                    }
                }

                // v1: physical devices only (simulators optional later).
                if (reality.Equals("simulated", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("Simulator", StringComparison.OrdinalIgnoreCase))
                    continue;

                var pairing = "";
                if (item.TryGetProperty("connectionProperties", out var cp)
                    && cp.TryGetProperty("pairingState", out var pairEl))
                    pairing = pairEl.GetString() ?? "";

                // A USB-paired phone often reports tunnelState "disconnected" until
                // a developer tunnel is opened. That phone is still the deploy target.
                var paired = pairing.Equals("paired", StringComparison.OrdinalIgnoreCase);
                var booted = !boot.Equals("shutdown", StringComparison.OrdinalIgnoreCase);
                var online = paired && booted;

                devices.Add(new DeployDevice(
                    DeployTargetOs.iOS,
                    id!,
                    $"{name} ({id![..Math.Min(8, id.Length)]}…)",
                    online));
            }
        }
        catch
        {
            // Fall through to empty; caller may try xctrace.
        }

        return devices
            .GroupBy(d => d.Id, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();
    }

    private static List<DeployDevice> ParseXctraceDevices(string? output)
    {
        var devices = new List<DeployDevice>();
        if (string.IsNullOrWhiteSpace(output))
            return devices;

        // Lines like: "Vlad's iPhone (18.1) (00008030-001A...)".
        // Skip the "== Simulators ==" section entirely (many sim lines omit the word "Simulator").
        var inSimulators = false;
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith("==", StringComparison.Ordinal))
            {
                inSimulators = line.Contains("Simulator", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (inSimulators)
                continue;
            if (line.Contains("Simulator", StringComparison.OrdinalIgnoreCase))
                continue;
            var m = Regex.Match(line, @"^(?<name>.+?)\s+\((?<os>[^)]+)\)\s+\((?<udid>[0-9A-Fa-f\-]+)\)$");
            if (!m.Success)
                continue;
            var name = m.Groups["name"].Value.Trim();
            var udid = m.Groups["udid"].Value.Trim();
            if (udid.Length < 8)
                continue;
            // Host Mac often appears under Devices without an OS version pair matching iPhone/iPad naming.
            if (!name.Contains("iPhone", StringComparison.OrdinalIgnoreCase)
                && !name.Contains("iPad", StringComparison.OrdinalIgnoreCase))
                continue;
            devices.Add(new DeployDevice(DeployTargetOs.iOS, udid, $"{name} ({udid[..8]}…)", IsOnline: true));
        }

        return devices;
    }

    private static string? ExtractAdbProp(string line, string key)
    {
        var idx = line.IndexOf(key, StringComparison.Ordinal);
        if (idx < 0) return null;
        var start = idx + key.Length;
        var end = line.IndexOf(' ', start);
        return end < 0 ? line[start..] : line[start..end];
    }

    public static string? ResolveAdbPath()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var sdkAdb = Path.Combine(home, "Library", "Android", "sdk", "platform-tools", "adb");
        if (OperatingSystem.IsWindows())
            sdkAdb = Path.Combine(home, "AppData", "Local", "Android", "Sdk", "platform-tools", "adb.exe");
        if (File.Exists(sdkAdb))
            return sdkAdb;

        var fromPath = FindOnPath(OperatingSystem.IsWindows() ? "adb.exe" : "adb");
        return fromPath;
    }

    private static string? FindOnPath(string exe)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir, exe);
                if (File.Exists(candidate))
                    return candidate;
            }
            catch
            {
                // ignore invalid PATH entries
            }
        }
        return null;
    }

    private static string? RunCapture(string fileName, string arguments)
    {
        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            proc.Start();
            var stdout = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(15_000);
            return string.IsNullOrWhiteSpace(stdout) ? proc.StandardError.ReadToEnd() : stdout;
        }
        catch
        {
            return null;
        }
    }
}
