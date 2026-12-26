using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using St2Native.Core.Emitters;
using St2Native.Core.Workspace;
using TalkDSL.Shared.Desktop;

namespace TalkDSL.Studio.Deploy;

public sealed class NativeDeployResult
{
    public bool Succeeded { get; init; }
    public string Message { get; init; } = "";
    public string Log { get; init; } = "";
}

public static class NativeDeployer
{
    public static async Task<NativeDeployResult> DeployAsync(
        SmalltalkWorkspace workspace,
        DeployTargetOs os,
        DeployDevice device,
        IProgress<string>? progress = null,
        CancellationToken ct = default)
    {
        try
        {
            progress?.Report("Emitting native targets…");
            var emitLog = await EmitTargetsFreshAsync(workspace, progress, ct).ConfigureAwait(false);

            var projectName = workspace.LastResolvedSpec?.Definition.Name ?? "Default";
            var baseOut = Path.Combine(workspace.ProjectRoot, "Generated", projectName);

            var result = os switch
            {
                DeployTargetOs.Android => await DeployAndroidAsync(baseOut, projectName, device, progress, ct).ConfigureAwait(false),
                DeployTargetOs.Mac => await DeployMacAsync(baseOut, projectName, progress, ct).ConfigureAwait(false),
                DeployTargetOs.Windows => await DeployWindowsAsync(baseOut, projectName, progress, ct).ConfigureAwait(false),
                DeployTargetOs.iOS => await DeployIosAsync(baseOut, projectName, device, progress, ct).ConfigureAwait(false),
                _ => Fail($"Unsupported OS: {os}")
            };

            if (!string.IsNullOrWhiteSpace(emitLog))
            {
                return new NativeDeployResult
                {
                    Succeeded = result.Succeeded,
                    Message = result.Message,
                    Log = emitLog + "\n" + result.Log
                };
            }
            return result;
        }
        catch (OperationCanceledException)
        {
            return Fail("Deploy cancelled.");
        }
        catch (Exception ex)
        {
            return Fail(ex.Message);
        }
    }

    /// <summary>
    /// Emits native targets. If <c>St2Native.Core.dll</c> or <c>St2Native.Cli.dll</c> on disk was
    /// rebuilt after this Browser process started, delegates to the fresh <c>St2Native.Cli</c>
    /// subprocess so Deploy never overwrites generated Kotlin/Swift with a stale in-memory emitter.
    /// </summary>
    private static async Task<string> EmitTargetsFreshAsync(
        SmalltalkWorkspace workspace,
        IProgress<string>? progress,
        CancellationToken ct)
    {
            var freshCli = FindOnDiskSt2NativeCliDll();
        if (freshCli is not null)
        {
            var args = BuildCliEmitArgs(workspace, freshCli);
            progress?.Report("Emitting with on-disk St2Native.Cli so Deploy never uses a stale in-memory emitter…");
            var (ok, cliLog) = await RunAsync("dotnet", args, workspace.ProjectRoot, null, ct, progress)
                .ConfigureAwait(false);
            if (ok)
            {
                // Refresh workspace metadata so LastResolvedSpec matches the emitted project name.
                await Task.Run(() => workspace.RefreshResolvedProject(), ct).ConfigureAwait(false);
                return cliLog;
            }
            // Fall back to in-process emit if CLI invocation failed unexpectedly.
            await Task.Run(() => workspace.RebuildAllTargets(), ct).ConfigureAwait(false);
            return cliLog;
        }

        await Task.Run(() => workspace.RebuildAllTargets(), ct).ConfigureAwait(false);
        return string.Empty;
    }

    private static string BuildCliEmitArgs(SmalltalkWorkspace workspace, string cliDll)
    {
        var sb = new StringBuilder();
        sb.Append('"').Append(cliDll).Append("\" \"").Append(workspace.ProjectRoot).Append('"');
        switch (workspace.EmissionMode)
        {
            case NativeEmissionMode.Standalone:
                sb.Append(" --standalone --arch ");
                sb.Append(workspace.StandaloneArchitecture switch
                {
                    StandaloneArchitecture.ViewModel => "viewmodel",
                    StandaloneArchitecture.UdfReducer => "udf",
                    _ => "mvu"
                });
                break;
            case NativeEmissionMode.NativeUi:
                sb.Append(" --native-ui --arch ");
                sb.Append(workspace.StandaloneArchitecture switch
                {
                    StandaloneArchitecture.ViewModel => "viewmodel",
                    StandaloneArchitecture.UdfReducer => "udf",
                    _ => "mvu"
                });
                break;
            case NativeEmissionMode.PureNative:
                sb.Append(" --pure-native");
                break;
            case NativeEmissionMode.Release:
                sb.Append(" --release");
                break;
            default:
                sb.Append(" --existing");
                break;
        }
        return sb.ToString();
    }

    private static string? FindOnDiskSt2NativeCliDll()
    {
        try
        {
            var coreAsmPath = typeof(SmalltalkWorkspace).Assembly.Location;
            if (string.IsNullOrWhiteSpace(coreAsmPath))
                return null;

            var coreDir = Path.GetDirectoryName(coreAsmPath);
            if (string.IsNullOrWhiteSpace(coreDir))
                return null;

            // Search up for src/St2Native.Cli/bin/Debug|Release/<tfm>/St2Native.Cli.dll
            var dir = new DirectoryInfo(coreDir);
            for (var depth = 0; depth < 6 && dir is not null; depth++, dir = dir.Parent)
            {
                var cliBin = Path.Combine(dir.FullName, "src", "St2Native.Cli", "bin");
                if (!Directory.Exists(cliBin))
                    continue;
                var newest = Directory.EnumerateFiles(cliBin, "St2Native.Cli.dll", SearchOption.AllDirectories)
                    .Select(p => new FileInfo(p))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .FirstOrDefault();
                if (newest is not null)
                    return newest.FullName;
            }
        }
        catch
        {
            // Best-effort CLI lookup; fall back to in-process emit.
        }
        return null;
    }

    private static async Task<NativeDeployResult> DeployAndroidAsync(
        string baseOut,
        string projectName,
        DeployDevice device,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        if (!device.IsOnline)
            return Fail($"Android device '{device.DisplayName}' is not online.");

        var androidDir = Path.Combine(baseOut, "KotlinAndroid");
        if (!Directory.Exists(androidDir) || !File.Exists(Path.Combine(androidDir, "settings.gradle.kts")))
            return Fail($"KotlinAndroid target missing at {androidDir}. Extract & Build first.");

        var (appId, mainActivityFqcn) = ResolveAndroidIdentity(androidDir, projectName);
        var javaHome = ResolveJavaHomePrefer21();
        var adb = DeviceDiscovery.ResolveAdbPath();
        if (adb is null)
            return Fail("adb not found.");

        var prepLog = new StringBuilder();
        progress?.Report($"Preparing device {device.DisplayName}…");
        var (_, waitLog) = await RunAsync(adb, $"-s {device.Id} wait-for-device", androidDir, null, ct, progress)
            .ConfigureAwait(false);
        prepLog.AppendLine(waitLog);

        // Only uninstall when the package is already on the phone (avoids noisy DELETE_FAILED_INTERNAL_ERROR on first deploy).
        var (pmOk, pmOut) = await RunAsync(adb, $"-s {device.Id} shell pm path {appId}", androidDir, null, ct, progress)
            .ConfigureAwait(false);
        if (pmOk && pmOut.Contains("package:", StringComparison.OrdinalIgnoreCase))
        {
            var (_, uninstallLog) = await RunAsync(adb, $"-s {device.Id} uninstall {appId}", androidDir, null, ct, progress)
                .ConfigureAwait(false);
            prepLog.AppendLine(uninstallLog);
        }

        progress?.Report($"Building & installing on {device.DisplayName}…");
        var androidHome = ResolveAndroidHome();
        if (androidHome is null)
            return Fail(
                "Android SDK not found. Set ANDROID_HOME or install the SDK under ~/Library/Android/sdk.");

        EnsureAndroidLocalProperties(androidDir, androidHome);

        var gradle = ResolveGradle(androidDir);
        if (gradle is null)
            return Fail(
                "gradle not found. Install Gradle (e.g. brew install gradle) or ensure gradlew can resolve it.");

        var env = new Dictionary<string, string?>
        {
            ["ANDROID_SERIAL"] = device.Id,
            ["JAVA_HOME"] = javaHome,
            ["ANDROID_HOME"] = androidHome,
            // GUI-launched Browser has a minimal PATH; keep Homebrew visible to Gradle plugins/tooling.
            ["PATH"] = PrependCommonBinPaths(Environment.GetEnvironmentVariable("PATH"))
        };

        var (ok, log) = await RunAsync(
            gradle,
            ":app:installDebug",
            androidDir,
            env,
            ct,
            progress).ConfigureAwait(false);

        // Auto-recover once from transient first-run Gradle/ADB/transform-cache failures (never retry Kotlin compile errors).
        if (!ok && IsTransientAndroidInstallFailure(log))
        {
            progress?.Report("Transient Gradle/ADB error detected — retrying installDebug once…");
            await RunAsync(adb, $"-s {device.Id} wait-for-device", androidDir, null, ct, progress)
                .ConfigureAwait(false);
            var (retryOk, retryLog) = await RunAsync(
                gradle,
                ":app:installDebug --rerun-tasks",
                androidDir,
                env,
                ct,
                progress).ConfigureAwait(false);
            ok = retryOk;
            log = log + "\n--- Retry (:app:installDebug --rerun-tasks) ---\n" + retryLog;
        }

        if (!ok)
            return new NativeDeployResult { Succeeded = false, Message = "Android installDebug failed.", Log = prepLog + "\n" + log };

        progress?.Report("Launching app…");
        // Clean cold launch: avoids Samsung/Android 14+ PackageUpdateActivity stealing the very first start.
        await RunAsync(adb, $"-s {device.Id} shell am force-stop {appId}", androidDir, null, ct, progress)
            .ConfigureAwait(false);
        await Task.Delay(300, ct).ConfigureAwait(false);

        // The installed launcher component is the source of truth. Namespace and
        // MainActivity.kt can disagree on a stale emit; start whatever the APK actually registered.
        var activity = await ResolveInstalledLauncherComponentAsync(adb, device.Id, appId, mainActivityFqcn, androidDir, ct, progress)
            .ConfigureAwait(false);
        var (launchOk, launchLog) = await RunAsync(adb, $"-s {device.Id} shell am start -W -n {activity}", androidDir, null, ct, progress)
            .ConfigureAwait(false);
        launchOk = launchOk && LaunchLogLooksSuccessful(launchLog);

        await Task.Delay(400, ct).ConfigureAwait(false);
        var (_, pidLog) = await RunAsync(adb, $"-s {device.Id} shell pidof {appId}", androidDir, null, ct, progress)
            .ConfigureAwait(false);
        var processAlive = AndroidProcessIsAlive(pidLog);

        if (!processAlive)
        {
            // One retry: first install can race Package Manager / Samsung update chrome.
            await Task.Delay(500, ct).ConfigureAwait(false);
            var retryStart = await RunAsync(adb, $"-s {device.Id} shell am start -W -n {activity}", androidDir, null, ct, progress)
                .ConfigureAwait(false);
            launchLog += "\n--- Retry launch ---\n" + retryStart.Log;
            launchOk = retryStart.Ok && LaunchLogLooksSuccessful(retryStart.Log);
            await Task.Delay(400, ct).ConfigureAwait(false);
            (_, pidLog) = await RunAsync(adb, $"-s {device.Id} shell pidof {appId}", androidDir, null, ct, progress)
                .ConfigureAwait(false);
            processAlive = AndroidProcessIsAlive(pidLog);
        }

        var combined = prepLog + "\n" + log + "\n" + launchLog + "\n" + pidLog;
        return launchOk && processAlive
            ? new NativeDeployResult { Succeeded = true, Message = $"Deployed to {device.DisplayName}.", Log = combined }
            : new NativeDeployResult { Succeeded = false, Message = "Install succeeded but launch failed.", Log = combined };
    }

    private static bool AndroidProcessIsAlive(string pidLog) =>
        pidLog.Split(['\n', '\r', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Any(token => token.Length > 0 && token.All(char.IsDigit));

    private static bool LaunchLogLooksSuccessful(string launchLog)
    {
        if (string.IsNullOrWhiteSpace(launchLog))
            return false;
        if (launchLog.Contains("Error type", StringComparison.OrdinalIgnoreCase)
            || launchLog.Contains("does not exist", StringComparison.OrdinalIgnoreCase)
            || launchLog.Contains("Unable to resolve", StringComparison.OrdinalIgnoreCase)
            || launchLog.Contains("Activity class", StringComparison.OrdinalIgnoreCase)
               && launchLog.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
            return false;
        return launchLog.Contains("Status: ok", StringComparison.OrdinalIgnoreCase)
               || launchLog.Contains("Starting: Intent", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> ResolveInstalledLauncherComponentAsync(
        string adb,
        string deviceId,
        string appId,
        string fallbackFqcn,
        string androidDir,
        CancellationToken ct,
        IProgress<string>? progress)
    {
        var fallback = $"{appId}/{fallbackFqcn}";
        var (_, resolveLog) = await RunAsync(
                adb,
                $"-s {deviceId} shell cmd package resolve-activity --brief -c android.intent.category.LAUNCHER {appId}",
                androidDir,
                null,
                ct,
                progress)
            .ConfigureAwait(false);
        foreach (var raw in resolveLog.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith(appId + "/", StringComparison.Ordinal) && line.Contains('.'))
                return line;
        }
        return fallback;
    }

    private static (string AppId, string MainActivityFqcn) ResolveAndroidIdentity(string androidDir, string projectName)
    {
        var defaultAppId = $"com.talkdsl.{SanitizeAppId(projectName)}";
        var defaultActivity = "com.talkdsl.generated.MainActivity";
        try
        {
            var appBuildPath = Path.Combine(androidDir, "app", "build.gradle.kts");
            var appId = defaultAppId;
            var namespacePkg = "com.talkdsl.generated";
            var kotlinPkg = namespacePkg;
            var hasNamespace = false;
            var hasKotlinPackage = false;
            if (File.Exists(appBuildPath))
            {
                var text = File.ReadAllText(appBuildPath);
                var appIdMatch = Regex.Match(text, @"applicationId\s*=\s*""([^""]+)""");
                if (appIdMatch.Success)
                    appId = appIdMatch.Groups[1].Value;
                var nsMatch = Regex.Match(text, @"namespace\s*=\s*""([^""]+)""");
                if (nsMatch.Success)
                {
                    namespacePkg = nsMatch.Groups[1].Value;
                    hasNamespace = true;
                }
            }

            var javaDir = Path.Combine(androidDir, "app", "src", "main", "java");
            if (Directory.Exists(javaDir))
            {
                var mainActivityPath = Directory.EnumerateFiles(javaDir, "MainActivity.kt", SearchOption.AllDirectories)
                    .FirstOrDefault();
                if (mainActivityPath is not null)
                {
                    var pkgMatch = Regex.Match(File.ReadAllText(mainActivityPath), @"^\s*package\s+([A-Za-z0-9_.]+)", RegexOptions.Multiline);
                    if (pkgMatch.Success)
                    {
                        kotlinPkg = pkgMatch.Groups[1].Value;
                        hasKotlinPackage = true;
                    }
                }
            }

            // Manifest android:name=".MainActivity" binds to Gradle namespace. Prefer
            // that component. If Standalone sources were scrubbed and namespace lagged,
            // the Kotlin package is the class that was actually compiled.
            var activityPkg = hasNamespace ? namespacePkg : kotlinPkg;
            if (hasNamespace && hasKotlinPackage
                && !string.Equals(namespacePkg, kotlinPkg, StringComparison.Ordinal))
                activityPkg = kotlinPkg;

            return (appId, $"{activityPkg}.MainActivity");
        }
        catch
        {
            return (defaultAppId, defaultActivity);
        }
    }

    private static bool IsTransientAndroidInstallFailure(string log)
    {
        if (string.IsNullOrWhiteSpace(log))
            return false;
        // Do not retry real Kotlin/Java compilation errors.
        if (log.Contains(":app:compileDebugKotlin FAILED", StringComparison.Ordinal))
            return false;
        return log.Contains("No connected devices", StringComparison.OrdinalIgnoreCase)
               || log.Contains("device offline", StringComparison.OrdinalIgnoreCase)
               || log.Contains("aar-metadata.properties", StringComparison.OrdinalIgnoreCase)
               || log.Contains("last-build.bin", StringComparison.OrdinalIgnoreCase)
               || log.Contains("Could not update", StringComparison.OrdinalIgnoreCase)
               || log.Contains("INSTALL_FAILED_ABORTED", StringComparison.OrdinalIgnoreCase)
               || log.Contains("Broken pipe", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<NativeDeployResult> DeployMacAsync(
        string baseOut,
        string projectName,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return Fail("Mac deploy requires running TalkDSL Studio on macOS.");

        var swiftDir = Path.Combine(baseOut, "Swift");
        var packageSwift = Path.Combine(swiftDir, "Package.swift");
        if (File.Exists(packageSwift))
        {
            progress?.Report("Launching Swift target on This Mac…");
            var (ok, log) = await StartDetachedAsync("swift", "run", swiftDir, ct, progress).ConfigureAwait(false);
            return ok
                ? new NativeDeployResult { Succeeded = true, Message = "Launched Swift app on This Mac.", Log = log }
                : new NativeDeployResult { Succeeded = false, Message = "Failed to start swift run.", Log = log };
        }

        var desktopDir = Path.Combine(baseOut, "CSharpDesktop");
        if (!Directory.Exists(desktopDir))
            return Fail("No Swift Package.swift or CSharpDesktop project found.");
        var csproj = Directory.GetFiles(desktopDir, "*.csproj").FirstOrDefault();
        if (csproj is null)
            return Fail("No Swift Package.swift or CSharpDesktop project found.");

        progress?.Report("Launching C# Desktop target on This Mac…");
        var (ok2, log2) = await StartDetachedAsync("dotnet", $"run --project \"{csproj}\"", desktopDir, ct, progress)
            .ConfigureAwait(false);
        return ok2
            ? new NativeDeployResult { Succeeded = true, Message = "Launched C# Desktop app on This Mac.", Log = log2 }
            : new NativeDeployResult { Succeeded = false, Message = "Failed to start dotnet run.", Log = log2 };
    }

    private static async Task<NativeDeployResult> DeployWindowsAsync(
        string baseOut,
        string projectName,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return Fail("Windows deploy requires running TalkDSL Studio on Windows.");

        var desktopDir = Path.Combine(baseOut, "CSharpDesktop");
        var csproj = Directory.GetFiles(desktopDir, "*.csproj").FirstOrDefault();
        if (csproj is null)
            return Fail($"CSharpDesktop project missing under {desktopDir}.");

        progress?.Report("Launching C# Desktop target on This PC…");
        var (ok, log) = await StartDetachedAsync("dotnet", $"run --project \"{csproj}\"", desktopDir, ct, progress)
            .ConfigureAwait(false);
        return ok
            ? new NativeDeployResult { Succeeded = true, Message = "Launched C# Desktop app on This PC.", Log = log }
            : new NativeDeployResult { Succeeded = false, Message = "Failed to start dotnet run.", Log = log };
    }

    private static async Task<NativeDeployResult> DeployIosAsync(
        string baseOut,
        string projectName,
        DeployDevice device,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return Fail("iOS deploy requires running TalkDSL Studio on macOS.");

        var iosDir = Path.Combine(baseOut, "SwiftIOS");
        if (!Directory.Exists(iosDir))
            return Fail(
                $"SwiftIOS target missing at {iosDir}. Extract & Build first. " +
                "Physical-device install needs a generated Xcode iOS host.");

        progress?.Report($"Building iOS app for {device.DisplayName}…");
        // Derived data stays out of the repo. Xcode writes the local environment into it.
        var derived = Path.Combine(Path.GetTempPath(), "talkdsl-ios-" + SanitizeAppId(projectName));
        var (buildOk, buildLog) = await RunAsync(
            "xcodebuild",
            $"-project \"{projectName}.xcodeproj\" -scheme \"{projectName}\" -configuration Debug " +
            $"-destination \"id={device.Id}\" -derivedDataPath \"{derived}\" -allowProvisioningUpdates build",
            iosDir,
            null,
            ct,
            progress).ConfigureAwait(false);
        if (!buildOk)
        {
            var message = "xcodebuild failed.";
            if (buildLog.Contains("No Accounts", StringComparison.OrdinalIgnoreCase))
                message = "Xcode has no Apple ID. Open Xcode, choose Settings, then Accounts, sign in, and Deploy again.";
            else if (buildLog.Contains("No profiles", StringComparison.OrdinalIgnoreCase)
                     || buildLog.Contains("requires a development team", StringComparison.OrdinalIgnoreCase))
                message = "This Mac has no iOS development certificate for the app. Sign in to Xcode with your Apple ID, then Deploy again.";
            return new NativeDeployResult { Succeeded = false, Message = message, Log = buildLog };
        }

        var appPath = Directory.GetDirectories(derived, "*.app", SearchOption.AllDirectories)
            .FirstOrDefault(p => p.Contains("/Debug-iphoneos/", StringComparison.OrdinalIgnoreCase)
                                 || p.Contains("Debug-iphoneos", StringComparison.OrdinalIgnoreCase));
        if (appPath is null)
            return new NativeDeployResult { Succeeded = false, Message = "Built .app not found under derived data.", Log = buildLog };

        progress?.Report("Installing on device…");
        var (installOk, installLog) = await RunAsync(
            "xcrun",
            $"devicectl device install app --device {device.Id} \"{appPath}\"",
            iosDir,
            null,
            ct,
            progress).ConfigureAwait(false);
        if (!installOk)
            return new NativeDeployResult { Succeeded = false, Message = "devicectl install failed.", Log = buildLog + "\n" + installLog };

        var bundleId = ReadIosBundleId(iosDir) ?? $"com.talkdsl.{SanitizeAppId(projectName)}";
        progress?.Report("Launching on device…");
        var (launchOk, launchLog) = await RunAsync(
            "xcrun",
            $"devicectl device process launch --device {device.Id} {bundleId}",
            iosDir,
            null,
            ct,
            progress).ConfigureAwait(false);
        var combined = buildLog + "\n" + installLog + "\n" + launchLog;
        return launchOk
            ? new NativeDeployResult { Succeeded = true, Message = $"Deployed to {device.DisplayName}.", Log = combined }
            : new NativeDeployResult
            {
                Succeeded = true,
                Message = $"Installed on {device.DisplayName} (launch skipped or failed).",
                Log = combined
            };
    }

    private static string? ReadIosBundleId(string iosDir)
    {
        var projects = Directory.Exists(iosDir)
            ? Directory.GetDirectories(iosDir, "*.xcodeproj")
            : [];
        foreach (var proj in projects)
        {
            var pbx = Path.Combine(proj, "project.pbxproj");
            if (!File.Exists(pbx)) continue;
            var match = Regex.Match(File.ReadAllText(pbx), @"PRODUCT_BUNDLE_IDENTIFIER = ([^;]+);");
            if (match.Success)
                return match.Groups[1].Value.Trim().Trim('"');
        }
        return null;
    }

    private static string SanitizeAppId(string projectName)
    {
        var sb = new StringBuilder();
        foreach (var ch in projectName.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
                sb.Append(ch);
        }
        return sb.Length == 0 ? "app" : sb.ToString();
    }

    /// <summary>
    /// Prefer an absolute Gradle binary so Deploy works when Browser PATH lacks Homebrew.
    /// Fall back to the project gradlew (which also searches common install locations).
    /// </summary>
    private static string? ResolveGradle(string androidDir)
    {
        foreach (var candidate in GradleBinaryCandidates())
        {
            if (File.Exists(candidate))
                return candidate;
        }

        var fromPath = FindExecutableOnPath(OperatingSystem.IsWindows() ? "gradle.bat" : "gradle");
        if (fromPath is not null)
            return fromPath;

        var wrapper = Path.Combine(androidDir, OperatingSystem.IsWindows() ? "gradlew.bat" : "gradlew");
        if (File.Exists(wrapper))
            return wrapper;

        return null;
    }

    private static IEnumerable<string> GradleBinaryCandidates()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            yield return Path.Combine(home, "scoop", "apps", "gradle", "current", "bin", "gradle.bat");
            yield return Path.Combine(home, ".sdkman", "candidates", "gradle", "current", "bin", "gradle.bat");
            yield break;
        }

        yield return "/opt/homebrew/bin/gradle";
        yield return "/usr/local/bin/gradle";
        yield return Path.Combine(home, ".sdkman", "candidates", "gradle", "current", "bin", "gradle");
        yield return Path.Combine(home, "gradle", "bin", "gradle");
    }

    private static string? FindExecutableOnPath(string exe)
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

    private static void EnsureAndroidLocalProperties(string androidDir, string androidHome)
    {
        var sdkDir = androidHome.Replace("\\", "/", StringComparison.Ordinal)
            .Replace(":", "\\:", StringComparison.Ordinal);
        File.WriteAllText(
            Path.Combine(androidDir, "local.properties"),
            $"## Written by TalkDSL Deploy\nsdk.dir={sdkDir}\n");
    }

    private static string PrependCommonBinPaths(string? existing)
    {
        var extras = OperatingSystem.IsWindows()
            ? Array.Empty<string>()
            : new[] { "/opt/homebrew/bin", "/usr/local/bin" };
        var parts = new List<string>();
        foreach (var e in extras)
        {
            if (Directory.Exists(e) && !parts.Contains(e, StringComparer.Ordinal))
                parts.Add(e);
        }
        if (!string.IsNullOrWhiteSpace(existing))
        {
            foreach (var p in existing.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!parts.Contains(p, StringComparer.Ordinal))
                    parts.Add(p);
            }
        }
        return string.Join(Path.PathSeparator, parts);
    }

    private static string? ResolveJavaHomePrefer21()
    {
        var candidates = new[]
        {
            "/Library/Java/JavaVirtualMachines/microsoft-21.jdk/Contents/Home",
            "/Library/Java/JavaVirtualMachines/jdk-17.jdk/Contents/Home",
            Environment.GetEnvironmentVariable("JAVA_HOME")
        };
        foreach (var c in candidates)
        {
            if (!string.IsNullOrWhiteSpace(c) && Directory.Exists(c))
                return c;
        }
        return Environment.GetEnvironmentVariable("JAVA_HOME");
    }

    private static string? ResolveAndroidHome()
    {
        var env = Environment.GetEnvironmentVariable("ANDROID_HOME")
                  ?? Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env))
            return env;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var mac = Path.Combine(home, "Library", "Android", "sdk");
        if (Directory.Exists(mac)) return mac;
        var win = Path.Combine(home, "AppData", "Local", "Android", "Sdk");
        if (Directory.Exists(win)) return win;
        return null;
    }

    /// <summary>Start a long-lived GUI process without waiting for exit.</summary>
    private static Task<(bool Ok, string Log)> StartDetachedAsync(
        string fileName,
        string arguments,
        string workingDirectory,
        CancellationToken ct,
        IProgress<string>? progress)
    {
        ct.ThrowIfCancellationRequested();
        var sb = new StringBuilder();
        sb.AppendLine($"$ {fileName} {arguments}  (detached)");
        progress?.Report($"{fileName} {arguments}");
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            var proc = Process.Start(psi);
            if (proc is null)
                return Task.FromResult((false, sb.AppendLine("Process.Start returned null.").ToString()));
            sb.AppendLine($"Started pid {proc.Id}.");
            // Don't wait — GUI apps stay alive until the user quits them.
            return Task.FromResult((true, sb.ToString()));
        }
        catch (Exception ex)
        {
            sb.AppendLine(ex.Message);
            return Task.FromResult((false, sb.ToString()));
        }
    }

    private static async Task<(bool Ok, string Log)> RunAsync(
        string fileName,
        string arguments,
        string workingDirectory,
        Dictionary<string, string?>? extraEnv,
        CancellationToken ct,
        IProgress<string>? progress)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"$ {fileName} {arguments}");
        progress?.Report($"{fileName} {arguments}");

        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };
        if (extraEnv is not null)
        {
            foreach (var (k, v) in extraEnv)
            {
                if (v is null) continue;
                proc.StartInfo.Environment[k] = v;
            }
        }

        proc.Start();
        var stdoutTask = proc.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);
        sb.AppendLine(stdout);
        if (!string.IsNullOrWhiteSpace(stderr))
            sb.AppendLine(stderr);
        return (proc.ExitCode == 0, sb.ToString());
    }

    private static NativeDeployResult Fail(string message)
        => new() { Succeeded = false, Message = message };
}
