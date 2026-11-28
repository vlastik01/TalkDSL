namespace BehaviorsEffectsMaui.Behaviors;

/// <summary>
/// Selects all text when an Entry receives focus (works on Mac Catalyst / iOS / Android).
/// </summary>
public sealed class SelectAllOnFocusBehavior : Behavior<InputView>
{
    protected override void OnAttachedTo(InputView bindable)
    {
        base.OnAttachedTo(bindable);
        bindable.Focused += OnFocused;
    }

    protected override void OnDetachingFrom(InputView bindable)
    {
        bindable.Focused -= OnFocused;
        base.OnDetachingFrom(bindable);
    }

    private static void OnFocused(object? sender, FocusEventArgs e)
    {
        if (sender is not Entry entry || string.IsNullOrEmpty(entry.Text))
            return;

        // Defer one tick so the native field has finished focusing (especially Mac Catalyst).
        entry.Dispatcher.DispatchAsync(() =>
        {
            entry.CursorPosition = 0;
            entry.SelectionLength = entry.Text.Length;
        });
    }
}
