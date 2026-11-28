# Migration gap — DisplayDynamicStyleInheritancePopup

- **Category:** `Other`
- **Source:** `StylePopupViewModel` / `DynamicStyleInheritancePopup`
- **Message:** Unsupported `new DynamicStyleInheritancePopup()` + `ShowPopupAsync`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `DisplayDynamicStyleInheritancePopup_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#displayDynamicStyleInheritancePopup -> [
    model at: #status putImmutable: 'Dynamic style inheritance popup (MVU overlay stub)'
].
```

## Host / emitter notes

- Declarative status/overlay stub; no `smallsharp.interop.json` for popup construction.