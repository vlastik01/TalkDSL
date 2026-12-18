using SmalltalkBrowser.Deploy;
using St2Native.Core.Migration.Xamarin;

namespace MigrationDashboard.ViewModels;

/// <summary>The one place that maps a deploy target to a <c>dotnet build -t:Run</c> command line for a MAUI project.</summary>
public static class MauiDeployCommand
{
    public static string TargetFramework(DeployTargetOs os, string dotnetVersion = XamarinMigrator.TargetFrameworkVersion) => os switch
    {
        DeployTargetOs.Android => $"{dotnetVersion}-android",
        DeployTargetOs.iOS => $"{dotnetVersion}-ios",
        DeployTargetOs.Mac => $"{dotnetVersion}-maccatalyst",
        DeployTargetOs.Windows => $"{dotnetVersion}-windows10.0.19041.0",
        _ => throw new ArgumentOutOfRangeException(nameof(os), os, null)
    };

    /// <summary>Arguments for <c>dotnet</c>. <paramref name="deviceId"/> is ignored for Mac / Windows (they run locally).</summary>
    public static string Arguments(DeployTargetOs os, string projectPath, string? deviceId, string dotnetVersion = XamarinMigrator.TargetFrameworkVersion)
    {
        var args = $"build \"{projectPath}\" -t:Run -f {TargetFramework(os, dotnetVersion)}";
        if (string.IsNullOrWhiteSpace(deviceId) || deviceId == "local")
            return args;
        return os switch
        {
            DeployTargetOs.Android => $"{args} -p:AdbTarget=\"-s {deviceId}\"",
            DeployTargetOs.iOS => $"{args} -p:RuntimeIdentifier=ios-arm64 -p:_DeviceName={deviceId}",
            _ => args
        };
    }

    /// <summary>Which targets a migrated output can run: the platforms present in its project files.</summary>
    public static IReadOnlyList<DeployTargetOs> SupportedTargets(XamarinMigrationResult result)
    {
        var targets = new List<DeployTargetOs>();
        if (ProjectFor(result, DeployTargetOs.Android) is not null)
            targets.Add(DeployTargetOs.Android);
        if (ProjectFor(result, DeployTargetOs.iOS) is not null)
            targets.Add(DeployTargetOs.iOS);
        return targets;
    }

    /// <summary>The project to build for <paramref name="os"/>: the single project, or the matching head in a multi-project layout.</summary>
    public static string? ProjectFor(XamarinMigrationResult result, DeployTargetOs os)
    {
        var tfm = TargetFramework(os);
        var candidates = result.Files
            .Where(f => f.Action == MigrationFileAction.Added && f.OutputPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.Combine(result.OutputDirectory, f.OutputPath));
        foreach (var project in candidates)
        {
            var text = File.ReadAllText(project);
            if (!text.Contains("<OutputType>Exe</OutputType>", StringComparison.Ordinal))
                continue;
            if (text.Contains(tfm + "<", StringComparison.Ordinal) || text.Contains(tfm + ";", StringComparison.Ordinal))
                return project;
        }
        return null;
    }
}
