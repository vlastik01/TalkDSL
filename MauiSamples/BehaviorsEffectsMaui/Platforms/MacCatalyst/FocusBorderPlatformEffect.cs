using CoreGraphics;
using Microsoft.Maui.Controls.Platform;
using UIKit;

namespace BehaviorsEffectsMaui.Effects;

/// <summary>Mac Catalyst platform resolution for <see cref="FocusBorderEffect"/> — stroke on focus.</summary>
public sealed class FocusBorderPlatformEffect : PlatformEffect
{
    private UITextField? _field;
    private nfloat _savedWidth;
    private CGColor? _savedColor;

    protected override void OnAttached()
    {
        var view = Control ?? Container;
        if (view is not UITextField field) return;

        _field = field;
        _savedWidth = field.Layer.BorderWidth;
        _savedColor = field.Layer.BorderColor;

        field.EditingDidBegin += OnEditingDidBegin;
        field.EditingDidEnd += OnEditingDidEnd;
        Apply(field.IsFirstResponder);
    }

    protected override void OnDetached()
    {
        if (_field is null) return;

        _field.EditingDidBegin -= OnEditingDidBegin;
        _field.EditingDidEnd -= OnEditingDidEnd;
        _field.Layer.BorderWidth = _savedWidth;
        _field.Layer.BorderColor = _savedColor;
        _field = null;
    }

    private void OnEditingDidBegin(object? sender, EventArgs e) => Apply(true);

    private void OnEditingDidEnd(object? sender, EventArgs e) => Apply(false);

    private void Apply(bool focused)
    {
        if (_field is null) return;
        if (!focused)
        {
            _field.Layer.BorderWidth = 0f;
            return;
        }

        var color = FocusBorderEffect.GetBorderColor(Element);
        _field.BorderStyle = UITextBorderStyle.None;
        _field.Layer.BorderWidth = 3f;
        _field.Layer.BorderColor = color.ToCGColor();
        _field.Layer.CornerRadius = 6f;
        _field.ClipsToBounds = true;
    }
}

file static class FocusBorderColorExtensions
{
    public static CGColor ToCGColor(this Color color)
        => new CGColor((nfloat)color.Red, (nfloat)color.Green, (nfloat)color.Blue, (nfloat)color.Alpha);
}
