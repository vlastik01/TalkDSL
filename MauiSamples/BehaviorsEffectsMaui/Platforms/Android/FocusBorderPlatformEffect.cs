using Android.Graphics.Drawables;
using Android.Views;
using Microsoft.Maui.Controls.Platform;
using AColor = Android.Graphics.Color;
using AView = Android.Views.View;

namespace BehaviorsEffectsMaui.Effects;

/// <summary>Android platform resolution for <see cref="FocusBorderEffect"/> — stroke on focus.</summary>
public sealed class FocusBorderPlatformEffect : PlatformEffect
{
    private Drawable? _original;
    private GradientDrawable? _focusedBg;
    private AView? _view;

    protected override void OnAttached()
    {
        if (Control is not AView view) return;
        _view = view;
        _original = view.Background?.Mutate();

        var mauiColor = FocusBorderEffect.GetBorderColor(Element);
        var stroke = AColor.Argb(
            (int)(mauiColor.Alpha * 255),
            (int)(mauiColor.Red * 255),
            (int)(mauiColor.Green * 255),
            (int)(mauiColor.Blue * 255));

        _focusedBg = new GradientDrawable();
        _focusedBg.SetColor(AColor.Transparent);
        _focusedBg.SetCornerRadius(16f);
        _focusedBg.SetStroke(6, stroke);

        view.FocusChange += OnFocusChange;
        Apply(view.IsFocused);
    }

    protected override void OnDetached()
    {
        if (_view is not null)
            _view.FocusChange -= OnFocusChange;

        if (_view is not null && _original is not null)
            _view.Background = _original;

        _focusedBg = null;
        _view = null;
        _original = null;
    }

    private void OnFocusChange(object? sender, AView.FocusChangeEventArgs e)
        => Apply(e.HasFocus);

    private void Apply(bool focused)
    {
        if (_view is null) return;
        _view.Background = focused && _focusedBg is not null
            ? _focusedBg
            : _original;
    }
}
