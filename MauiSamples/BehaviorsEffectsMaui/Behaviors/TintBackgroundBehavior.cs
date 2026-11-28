namespace BehaviorsEffectsMaui.Behaviors;

/// <summary>
/// Applies BackgroundColor / Opacity to the host. Re-applies when XAML sets
/// bindable properties (OnAttached alone is too early for some Mac Catalyst paths).
/// </summary>
public sealed class TintBackgroundBehavior : Behavior<VisualElement>
{
    public static readonly BindableProperty BackgroundColorProperty =
        BindableProperty.Create(
            nameof(BackgroundColor),
            typeof(Color),
            typeof(TintBackgroundBehavior),
            Colors.Transparent,
            propertyChanged: OnVisualChanged);

    public static readonly BindableProperty OpacityProperty =
        BindableProperty.Create(
            nameof(Opacity),
            typeof(double),
            typeof(TintBackgroundBehavior),
            1.0,
            propertyChanged: OnVisualChanged);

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

    private VisualElement? _host;

    protected override void OnAttachedTo(VisualElement bindable)
    {
        base.OnAttachedTo(bindable);
        _host = bindable;
        Apply();
    }

    protected override void OnDetachingFrom(VisualElement bindable)
    {
        _host = null;
        base.OnDetachingFrom(bindable);
    }

    private static void OnVisualChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is TintBackgroundBehavior behavior)
            behavior.Apply();
    }

    private void Apply()
    {
        if (_host is null) return;
        _host.BackgroundColor = BackgroundColor;
        _host.Opacity = Opacity;
    }
}
