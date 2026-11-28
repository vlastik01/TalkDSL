# Migration gap — OnMore

- **Category:** `Other`
- **Source:** `UpdatingPopupViewModel.OnMore`
- **Message:** Unsupported `Application.Current?.Windows[0].Page` guard / nested popup navigation.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `OnMore_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#onMore -> [
    model at: #status putImmutable: 'OnMore: nested UpdatingPopup (MVU stub)'
].
#todoGap -> [
    model at: #status putImmutable: 'Popup navigation stubbed — no Application.Current in MVP'
].
```

## Host / emitter notes

- Prefer `#status` + optional overlay `Card` instead of `IPopupService` / `ShowPopupAsync`.
- Optional later: modal route in MVU router.