namespace St2Native.Core.Interpreter;

/// <summary>
/// Host-updated window and display metrics. <c>Screen width</c> / <c>height</c> /
/// <c>orientation</c> / <c>sizeClass</c> / <c>platform</c> read these values.
/// Defaults match the historical 1024×768 landscape desktop probe.
/// </summary>
public static class ScreenMetrics
{
    public static int Width { get; private set; } = 1024;
    public static int Height { get; private set; } = 768;
    public static string Orientation { get; private set; } = "landscape";
    public static string SizeClass { get; private set; } = "expanded";
    public static string Platform { get; private set; } = "MacCatalyst";

    /// <summary>MAUI phone idiom: narrower than 600, the same rule Android applies to smallestScreenWidthDp.</summary>
    public static bool IsPhone => Width < 600;

    public static bool IsLandscape =>
        Orientation.Contains("landscape", StringComparison.OrdinalIgnoreCase);

    public static void Set(int width, int height, string? orientation, string? platform)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        var raw = (orientation ?? "").Trim();
        if (raw.Length == 0)
            Orientation = Width >= Height ? "landscape" : "portrait";
        else if (raw.Contains("portrait", StringComparison.OrdinalIgnoreCase))
            Orientation = "portrait";
        else
            Orientation = "landscape";

        Platform = string.IsNullOrWhiteSpace(platform) ? "MacCatalyst" : platform.Trim();
        SizeClass = Width < 600 ? "compact" : Width < 840 ? "medium" : "expanded";
    }
}
