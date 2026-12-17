# Migration gap — Trigger

- **Category:** `Behavior`
- **Source:** MAUI `Trigger` on `IsFocused` / `Style.Triggers`
- **Message:** Property trigger on Entry.IsFocused.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `Trigger_*` share subject.

## Implemented Smalltalk

```smalltalk
#focusName -> [
    model at: #focusedKey putImmutable: 'name'
].
#blurFocus -> [
    model at: #focusedKey putImmutable: ''
].
```

## Host / emitter notes

- `MauiTriggerParityHoister` stamps `ssFocusBg` / `onFocus:` / `onBlur:` on every Entry when a page Trigger or implicit Entry style sets BackgroundColor on IsFocused.
- Live TextField dispatches `onFocus:` / `onBlur:`. Focused fill is `#F59E0B`.
