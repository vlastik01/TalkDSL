namespace SmalltalkBrowser.Deploy;

public enum DeployTargetOs
{
    Android,
    iOS,
    Mac,
    Windows
}

public sealed record DeployDevice(
    DeployTargetOs Os,
    string Id,
    string DisplayName,
    bool IsOnline,
    string? UnavailableReason = null)
{
    public override string ToString() => DisplayName;
}

public static class DeployTargetOsExtensions
{
    public static string ToDisplayName(this DeployTargetOs os) => os switch
    {
        DeployTargetOs.Android => "Android",
        DeployTargetOs.iOS => "iOS",
        DeployTargetOs.Mac => "Mac",
        DeployTargetOs.Windows => "Windows",
        _ => os.ToString()
    };

    public static DeployTargetOs? ParseDisplayName(string? name) => name switch
    {
        "Android" => DeployTargetOs.Android,
        "iOS" => DeployTargetOs.iOS,
        "Mac" => DeployTargetOs.Mac,
        "Windows" => DeployTargetOs.Windows,
        _ => null
    };
}
