using Android.Graphics.Drawables;
using Microsoft.Maui.Controls.Platform;
using AView = Android.Views.View;

namespace BehaviorsEffectsMaui.Effects;

/// <summary>Android platform resolution for <see cref="FocusBorderEffect"/>.</summary>
public sealed class FocusBorderPlatformEffect : PlatformEffect
{
    private Drawable? _original;

    protected override void OnAttached()
    {
        if (Control is not AView view) return;
        _original = view.Background;
        view.SetBackgroundColor(Android.Graphics.Color.ParseColor("#34C759"));
    }

    protected override void OnDetached()
    {
        if (Control is AView view && _original is not null)
            view.Background = _original;
    }
}
