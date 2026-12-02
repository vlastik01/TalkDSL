# Migration gap — ChangeLayout

- **Category:** `Other`
- **Source:** State / layout converter ViewModels (`ChangeLayoutCommand`)
- **Message:** Unsupported C# `switch` toggling layout enum (`None` ↔ `Success`).
- **Status:** Resolved (bundled SmallSharp catalog). No interop / Platforms/*.st.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#todoGap -> [ model ].
#changeLayout -> [
    | state |
    state := (model at: #layoutState) asString.
    state := (state == 'Success') ifTrue: [ 'None' ] ifFalse: [ 'Success' ].
    model at: #layoutState putImmutable: state
].
```

## Host / emitter notes

- Prefer declarative `#layoutState` string toggle; StateToBoolean compares to `'Success'` in the view.
