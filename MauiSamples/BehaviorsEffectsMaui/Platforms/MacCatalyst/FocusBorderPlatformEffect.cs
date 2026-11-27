using CoreAnimation;
using CoreGraphics;
using Microsoft.Maui.Controls.Platform;
using UIKit;

namespace BehaviorsEffectsMaui.Effects;

/// <summary>Mac Catalyst platform resolution for <see cref="FocusBorderEffect"/>.</summary>
public sealed class FocusBorderPlatformEffect : PlatformEffect
{
    private CALayer? _border;

    protected override void OnAttached()
    {
        var view = Control ?? Container;
        if (view is null) return;

        var color = FocusBorderEffect.GetBorderColor(Element);
        var cg = color.ToCGColor();

        // Entry on Catalyst may be UITextField or a wrapper UIView.
        if (view is UITextField field)
        {
            field.BorderStyle = UITextBorderStyle.None;
            field.Layer.BorderWidth = 2f;
            field.Layer.BorderColor = cg;
            field.Layer.CornerRadius = 6f;
            field.ClipsToBounds = true;
            return;
        }

        _border = new CALayer
        {
            BorderWidth = 2f,
            BorderColor = cg,
            CornerRadius = 6f,
            Frame = view.Bounds,
            NeedsDisplayOnBoundsChange = true
        };
        view.Layer?.AddSublayer(_border);
    }

    protected override void OnDetached()
    {
        var view = Control ?? Container;
        if (view is UITextField field)
        {
            field.Layer.BorderWidth = 0f;
            field.BorderStyle = UITextBorderStyle.RoundedRect;
        }

        _border?.RemoveFromSuperLayer();
        _border = null;
    }
}

file static class FocusBorderColorExtensions
{
    public static CGColor ToCGColor(this Color color)
        => new CGColor((nfloat)color.Red, (nfloat)color.Green, (nfloat)color.Blue, (nfloat)color.Alpha);
}
