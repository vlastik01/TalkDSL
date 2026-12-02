# Migration gap — StopListenWithCanceledToken

- **Category:** `Other`
- **Source:** `SpeechToTextViewModel` canceled token StopListenAsync
- **Message:** Local declaration uses unsupported C# expression: `using var canceledTokenSource = new CancellationTokenSource();`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#stopListenWithCanceledToken -> [
    | next |
    next := model at: #isWaitingForSpeech putImmutable: false.
    next := next at: #canStopListenExecute putImmutable: false.
    next := next at: #canStartListenExecute putImmutable: true.
    next := next at: #state putImmutable: 'Stopped (canceled token)'.
    next := next at: #status putImmutable: 'StopListenAsync with a canceled token returned without an exception'.
    next withCmd: (Cmd cancel: #speechListen)
].
```

## Host / emitter notes

- Cancels the keyed `#speechListen` Cmd (macOS helper process is killed via the task CTS).
