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
- Desktop / Kotlin / Swift: same focus* props.
