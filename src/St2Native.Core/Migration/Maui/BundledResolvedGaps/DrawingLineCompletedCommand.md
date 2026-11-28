# Migration gap — DrawingLineCompletedCommand

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/DrawingLineCompletedCommand.md`
- **Message:** Unsupported C# Logs line points count
- **Status:** Resolved (bundled SmallSharp catalog). Sibling DrawingLineCompletedCommand_* share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#drawingLineCompleted -> [
    | next count log |
    count := ((msg at: #value) == nil) ifTrue: [ 10 ] ifFalse: [ msg at: #value ].
    log := 'DrawingLineCompletedCommand executed.', String crlf, 'Line points count: ', count asString, String crlf, (model at: #logs) asString.
    next := model at: #logs putImmutable: log.
    next at: #status putImmutable: ('Line completed (' , count asString , ' pts)')
].
```

## Host / emitter notes

- Mirror AddNewLineCommand logging in #logs.
