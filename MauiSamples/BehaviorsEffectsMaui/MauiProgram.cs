using CommunityToolkit.Maui;
using BehaviorsEffectsMaui.Effects;

namespace BehaviorsEffectsMaui;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            // Ensure classic EffectsFactory is registered (MAUI 11 + trim can omit it).
            .ConfigureEffects(effects =>
            {
                effects.Add<FocusBorderEffect, FocusBorderPlatformEffect>();
            });
        return builder.Build();
    }
}
