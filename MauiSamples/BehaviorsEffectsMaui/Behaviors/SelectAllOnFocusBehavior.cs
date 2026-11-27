namespace BehaviorsEffectsMaui.Behaviors;

/// <summary>
/// Custom Behavior: selects all text when an Entry/Editor receives focus.
/// Migrator should hoist this to a platform stub (#behavior_SelectAllOnFocusBehavior)
/// or map Focused → a SmallSharp focus hook.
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
        if (sender is Entry entry)
            entry.CursorPosition = 0;
        // Full select-all needs platform cursor/selection APIs; sample keeps attach lifecycle.
        if (sender is Entry e2 && !string.IsNullOrEmpty(e2.Text))
            e2.CursorPosition = 0;
    }
}
