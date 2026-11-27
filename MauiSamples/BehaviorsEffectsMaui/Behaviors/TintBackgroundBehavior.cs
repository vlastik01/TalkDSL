namespace BehaviorsEffectsMaui.Behaviors;

/// <summary>
/// Custom Behavior with static visual properties — migrator should bake
/// BackgroundColor / Opacity onto the host widget.
/// </summary>
public sealed class TintBackgroundBehavior : Behavior<VisualElement>
{
    public static readonly BindableProperty BackgroundColorProperty =
        BindableProperty.Create(nameof(BackgroundColor), typeof(Color), typeof(TintBackgroundBehavior), Colors.Transparent);

    public static readonly BindableProperty OpacityProperty =
        BindableProperty.Create(nameof(Opacity), typeof(double), typeof(TintBackgroundBehavior), 1.0);

    public Color BackgroundColor
    {
        get => (Color)GetValue(BackgroundColorProperty);
        set => SetValue(BackgroundColorProperty, value);
    }

    public double Opacity
    {
        get => (double)GetValue(OpacityProperty);
        set => SetValue(OpacityProperty, value);
    }

    protected override void OnAttachedTo(VisualElement bindable)
    {
        base.OnAttachedTo(bindable);
        Apply(bindable);
    }

    protected override void OnDetachingFrom(VisualElement bindable)
    {
        base.OnDetachingFrom(bindable);
    }

    private void Apply(VisualElement element)
    {
        element.BackgroundColor = BackgroundColor;
        element.Opacity = Opacity;
    }
}
