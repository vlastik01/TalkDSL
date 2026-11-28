# Migration gap — DisplayStyleInheritancePopup

- **Category:** `Other`
- **Source:** `StylePopupViewModel` / `StyleInheritancePopup`
- **Message:** Unsupported `new StyleInheritancePopup()` + `ShowPopupAsync`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `DisplayStyleInheritancePopup_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#displayStyleInheritancePopup -> [
    model at: #status putImmutable: 'Style inheritance popup (MVU overlay stub)'
].
```

## Host / emitter notes

- Prefer `#status` + inline `Card` modal over MAUI popup types.
- Same pattern as bundled `DisplayExplicitStylePopup.md`.