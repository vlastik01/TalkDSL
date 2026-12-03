# Migration gap — DrawingLineCancelledCommand

- **Category:** `Other`
- **Source:** `DrawingViewViewModel` `DrawingLineCancelledCommand`
- **Message:** Unsupported log prepend statement.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#drawingLineCancelled -> [
    | log next |
    log := 'DrawingLineCancelledCommand executed.', String crlf, '', String crlf, '', (model at: #logs) asString.
    next := model at: #logs putImmutable: log.
    next at: #status putImmutable: 'Drawing line cancelled'
].
```

## Host / emitter notes

- Same `#logs` string pattern as `#addNewLine`, `#drawingLineStarted`, etc.
- DrawingView host wires `onLineCancelled:` when the pointer capture is lost mid-stroke.