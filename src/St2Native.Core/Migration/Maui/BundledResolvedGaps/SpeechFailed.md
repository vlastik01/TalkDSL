# Migration gap — SpeechFailed

- **Category:** `Other`
- **Source:** `SpeechToText` start/listen errors
- **Message:** Permission or recognizer failures.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#speechFailed -> [
    | next err |
    err := ((msg at: #error) == nil) ifTrue: [ 'Speech recognition failed' ] ifFalse: [ (msg at: #error) asString ].
    next := model at: #recognitionText putImmutable: err.
    next := next at: #isWaitingForSpeech putImmutable: false.
    next := next at: #canStopListenExecute putImmutable: false.
    next := next at: #canStartListenExecute putImmutable: true.
    next := next at: #state putImmutable: 'Error'.
    next at: #status putImmutable: err
].
```
