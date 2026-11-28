namespace BehaviorsEffectsMaui.Effects;

/// <summary>
/// Classic MAUI RoutingEffect — platform renderers draw a focus border.
/// XAML attaches via Effects collection; migrator should hoist/bake BorderColor.
/// </summary>
public sealed class FocusBorderEffect : RoutingEffect
{
    public const string ResolutionGroup = "BehaviorsEffectsMaui";
    public const string EffectName = "FocusBorderEffect";
    public const string EffectId = ResolutionGroup + "." + EffectName;

    public FocusBorderEffect() : base(EffectId)
    {
    }

    public static readonly BindableProperty BorderColorProperty =
        BindableProperty.CreateAttached(
            "BorderColor",
            typeof(Color),
            typeof(FocusBorderEffect),
            Colors.Green);

    public static Color GetBorderColor(BindableObject view)
        => (Color)view.GetValue(BorderColorProperty);

    public static void SetBorderColor(BindableObject view, Color value)
        => view.SetValue(BorderColorProperty, value);
}
