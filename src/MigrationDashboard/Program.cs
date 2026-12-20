using Avalonia;

namespace MigrationDashboard;

internal sealed class Program
{
    public static string? InitialSourcePath { get; private set; }
    public static string? InitialOutputPath { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        var positional = args.TakeWhile(a => !a.StartsWith('-')).ToArray();
        InitialSourcePath = positional.ElementAtOrDefault(0);
        InitialOutputPath = positional.ElementAtOrDefault(1);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args[positional.Length..]);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
