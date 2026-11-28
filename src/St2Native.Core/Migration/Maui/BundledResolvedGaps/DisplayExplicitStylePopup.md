# Migration gap — DisplayExplicitStylePopup

- **Category:** `Other`
- **Source:** `StylePopupViewModel` / `ExplicitStylePopup`
- **Message:** Unsupported `new ExplicitStylePopup()` + `ShowPopupAsync`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `DisplayExplicitStylePopup_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#displayExplicitStylePopup -> [
    model at: #status putImmutable: 'Explicit style popup (MVU overlay stub)'
].
```

## Host / emitter notes

- Prefer `#status` / modal `Card` overlay in `view:dispatch:` over native popup handlers.
- Optional later: `Cmd` + platform dialog; keep command body as status text for samples.