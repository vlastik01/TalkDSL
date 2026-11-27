namespace BehaviorsEffectsMaui.Effects;

/// <summary>
/// Classic MAUI RoutingEffect — platform renderers draw a focus border.
/// XAML attaches via Effects collection; migrator should hoist to a stub
/// (#effect_FocusBorderEffect) and/or bake BorderColor when provided.
/// </summary>
public sealed class FocusBorderEffect : RoutingEffect
{
    public const string EffectId = "BehaviorsEffectsMaui.FocusBorderEffect";

    public FocusBorderEffect() : base(EffectId)
    {
    }

    public static readonly BindableProperty BorderColorProperty =
        BindableProperty.CreateAttached(
            "BorderColor",
            typeof(Color),
            typeof(FocusBorderEffect),
            Colors.Green,
            propertyChanged: OnBorderColorChanged);

    public static Color GetBorderColor(BindableObject view)
        => (Color)view.GetValue(BorderColorProperty);

    public static void SetBorderColor(BindableObject view, Color value)
        => view.SetValue(BorderColorProperty, value);

    private static void OnBorderColorChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is not VisualElement element)
            return;

        var existing = element.Effects.OfType<FocusBorderEffect>().FirstOrDefault();
        if (existing is null)
            element.Effects.Add(new FocusBorderEffect());
    }
}

/// <summary>No-op shared platform effect so the sample compiles without native stubs.</summary>
public sealed class FocusBorderPlatformEffect : RoutingEffect
{
    public FocusBorderPlatformEffect() : base(FocusBorderEffect.EffectId)
    {
    }
}
