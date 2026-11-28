# Migration gap — DrawingLineStartedCommand

- **Category:** `Other`
- **Source:** `DrawingViewViewModel` / `DrawingLineStartedCommand`
- **Message:** Unsupported log assignment with point coordinates.
- **Status:** Resolved (bundled SmallSharp catalog). Pair with bundled `AddNewLineCommand.md`.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#drawingLineStarted -> [
    | next x y line log |
    x := 0.
    y := 0.
    (msg at: #value) isKindOf: Dictionary ifTrue: [
        x := ((msg at: #value) at: #x) ifNil: [ 0 ].
        y := ((msg at: #value) at: #y) ifNil: [ 0 ]
    ].
    line := 'DrawingLineStartedCommand executed.', String crlf, 'Point: ', x asString, ':', y asString.
    log := line, '
', (model at: #logs) asString.
    next := model at: #logs putImmutable: log.
    next at: #status putImmutable: line
].
```

## Host / emitter notes

- Wire `DrawingView` gestures to dispatch `#{ #type -> #drawingLineStarted. #value -> #{ #x -> … #y -> … } }` when available.
- MVP logs coordinates without native drawing host.