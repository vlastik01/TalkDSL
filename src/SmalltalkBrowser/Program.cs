using Avalonia;

namespace SmalltalkBrowser;

internal sealed class Program
{
    public static string? InitialProjectPath { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length > 0 && !args[0].StartsWith('-'))
        {
            InitialProjectPath = args[0];
            args = args[1..];
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
