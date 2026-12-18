# Migration gap — Trigger

- **Category:** `Behavior`
- **Source:** MAUI `Trigger` on `IsFocused` / `Style.Triggers`
- **Message:** Property trigger on Entry.IsFocused.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `Trigger_*` share subject.

## Implemented Smalltalk

```smalltalk
TextField new
    backgroundColor: '{AppThemeBinding Light=#EAE7F3, Dark=#2A2737}';
    focusBackgroundColor: '#F59E0B';
    focusForegroundColor: '#17151F';
    focusPlaceholderColor: '#3F3B4D';
    placeholder: 'Enter name';
    yourself
```

## Host / emitter notes

- MAUI `Trigger Property="IsFocused"` setters map to declarative `focusBackgroundColor:` /
  `focusForegroundColor:` / `focusPlaceholderColor:` — the host paints them on GotFocus /
  LostFocus (no `focusedKey` MVU round-trip).
- `MauiTriggerParityHoister` stamps `ssFocusBg` / `ssFocusFg` / `ssFocusPh`; emitter emits the
  focus* cascades.
- Live: `HOST_PARITY: TextFieldPropertyTrigger` (`WireTextFieldPropertyTriggerChrome`).
  Fluent paints `:focus` from `TextControlBackgroundFocused` etc., so the host sets those
  resources on the TextBox — `TextBox.Background` alone is hidden while focused.
- Desktop / Kotlin / Swift: same focus* props.

## EnterActions / ExitActions (FadeTriggerAction)

```smalltalk
TextField new
    backgroundColor: '#FFFFFF';
    animateOnFocus: #{ #kind -> #colorTo. #background -> '#FF00FF'. #ms -> 1000. #easing -> #Linear. #rate -> 16 };
    animateOnBlur: #{ #kind -> #colorTo. #background -> '#FFFFFF'. #ms -> 1000. #easing -> #Linear. #rate -> 16 };
    yourself
```

- `Trigger Property="IsFocused"` with `Trigger.EnterActions` / `ExitActions` holding a custom
  `TriggerAction` that tweens `BackgroundColor` → `animateOnFocus:` / `animateOnBlur:` colorTo.
- `MauiColorTriggerActionExtractor` reads the action's C# (`Color.FromRgb(…, val, …)` endpoints,
  `length:`, `Easing.*`, and the `StartsFrom == 1 ? d : 1 - d` direction against each action's
  XAML attributes). Missing source falls back to the sample fade (magenta, 1000 ms, Linear).
- No `focusedKey` / `onFocus:` / `onBlur:` round-trip — a rebuild mid-tween destroys the field.
- Live: `HOST_PARITY: TextFieldColorToFluentResources` — colorTo tweens the TextBox via Fluent
  `TextControlBackground*` resources, the fade owns the fill (focus chrome does not snap it back),
  and a new fade cancels the running one (MAUI `Animate(name, …)`).
- Swift / Kotlin: `animateOnFocus:` not played yet (open row in `HostParityGaps.md`).
