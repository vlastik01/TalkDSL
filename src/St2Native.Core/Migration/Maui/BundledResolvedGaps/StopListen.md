# Migration gap — StopListen

- **Category:** `Other`
- **Source:** `OfflineSpeechToTextViewModel` / `SpeechToTextViewModel.StopListenAsync`
- **Message:** Unsupported `await speechToText.StopListenAsync(token)`.
- **Status:** Resolved (bundled SmallSharp catalog). Complements bundled `StartListen.md`.

## Implemented Smalltalk

```smalltalk
#stopListen -> [
    | next |
    next := model at: #isWaitingForSpeech putImmutable: false.
    next := next at: #canStopListenExecute putImmutable: false.
    next := next at: #canStartListenExecute putImmutable: true.
    next := next at: #state putImmutable: 'Idle'.
    next := next at: #recognitionText putImmutable: 'Welcome to .NET MAUI Community Toolkit!'.
    next at: #status putImmutable: 'Stopped listening'
].
```

## Host / emitter notes

- Flip the same flags as `StartListen.md`.
