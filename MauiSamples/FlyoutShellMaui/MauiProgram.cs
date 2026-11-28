namespace FlyoutShellMaui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureMauiHandlers(_ =>
            {
                // Scanner sees ConfigureMauiHandlers here. Do not call RegisterBrokenFlyoutHandler —
                // that stub is not a ViewHandler and aborts Mac Catalyst at launch.
            });
        return builder.Build();
    }

    /// <summary>
    /// Migration fixture only. FlyoutMigrationRouter / MauiProjectScanner match this AddHandler text
    /// to escalate to FlyoutAgent. Never call from CreateMauiApp.
    /// </summary>
    public static void RegisterBrokenFlyoutHandler(IMauiHandlersCollection handlers)
        => handlers.AddHandler(typeof(FlyoutPage), typeof(FlyoutPageHandler));
}

/// <summary>Empty stub kept for the migration agent-escalation sample. Not a valid ViewHandler.</summary>
public class FlyoutPageHandler
{
}
