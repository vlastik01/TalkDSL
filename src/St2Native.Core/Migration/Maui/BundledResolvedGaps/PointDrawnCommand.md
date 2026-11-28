# Migration gap — PointDrawnCommand

- **Category:** `Other`
- **Source:** `DrawingViewViewModel.PointDrawnCommand`
- **Message:** Unsupported C# statement appending point coordinates to `Logs`.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Appends simulated point coords to `#logs` from message payload.

```smalltalk
"In update:model:"
#pointDrawn -> [
    | x y line next |
    x := ((msg at: #x) == nil) ifTrue: [ 0 ] ifFalse: [ msg at: #x ].
    y := ((msg at: #y) == nil) ifTrue: [ 0 ] ifFalse: [ msg at: #y ].
    line := 'PointDrawnCommand executed.', String crlf, 'Point: ', x asString, ':', y asString.
    next := model at: #logs putImmutable: (line, String crlf, (model at: #logs) asString).
    next at: #status putImmutable: 'Point drawn'
].
```

## Host / emitter notes

- Prefer declarative MVU in `DrawingViewPageApp` over Platforms/*.st.
- Catalog symbol: `#pointDrawn` (also ` #todoGap` when subject matches).
