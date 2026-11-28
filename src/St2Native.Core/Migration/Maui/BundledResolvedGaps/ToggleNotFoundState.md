# Migration gap — ToggleNotFoundState

- **Category:** `Other`
- **Source:** `StateContainerViewModel` NotFoundState switch
- **Message:** Unsupported switch assigning `NotFoundState`.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Toggles `#notFoundState` between empty and `NotFound` like MAUI switch expression.

```smalltalk
"In update:model:"
#toggleNotFoundState -> [
    | next cur |
    cur := (model at: #notFoundState) asString.
    cur := (cur == 'NotFound') ifTrue: [ '' ] ifFalse: [ 'NotFound' ].
    next := model at: #notFoundState putImmutable: cur.
    next at: #status putImmutable: ('NotFoundState: ' , ((cur == '') ifTrue: [ 'null' ] ifFalse: [ cur ]))
].
```

## Host / emitter notes

- Prefer declarative MVU in `StateContainerPageApp` over Platforms/*.st.
- Catalog symbol: `#toggleNotFoundState` (also ` #todoGap` when subject matches).
