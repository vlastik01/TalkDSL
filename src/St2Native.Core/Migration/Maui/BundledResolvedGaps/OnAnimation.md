# Migration gap — OnAnimation

- **Category:** `Other`
- **Source:** `AnimationBehaviorViewModel` `AnimationCommand` / Snackbar
- **Message:** Unsupported `Snackbar.Make(…).Show`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `OnAnimation_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#animation -> [
    model at: #status putImmutable: 'AnimationCommand is triggered.'
].
```

## Host / emitter notes

- Map Snackbar/Toast to `#status` or inline `Label` until toolkit host exists.
- Keep `animateOnTap:` / `withCmd: (Cmd animate: …)` declarative on widgets.