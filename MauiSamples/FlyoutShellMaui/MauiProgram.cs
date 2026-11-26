namespace FlyoutShellMaui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureMauiHandlers(handlers =>
            {
                handlers.AddHandler(typeof(FlyoutPage), typeof(FlyoutPageHandler));
            });
        return builder.Build();
    }
}

public class FlyoutPageHandler
{
}
