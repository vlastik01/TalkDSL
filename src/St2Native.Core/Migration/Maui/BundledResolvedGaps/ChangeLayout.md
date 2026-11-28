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
    | next state isSuccess |
    state := (model at: #layoutState) asString.
    state := (state == 'Success') ifTrue: [ 'None' ] ifFalse: [ 'Success' ].
    isSuccess := state == 'Success'.
    next := model at: #layoutState putImmutable: state.
    next at: #status putImmutable: ('LayoutState is Success: ' , isSuccess asString)
].
```

## Host / emitter notes

- Prefer declarative `#layoutState` string toggle; mirror StateToBoolean by comparing to `'Success'` in the view.
