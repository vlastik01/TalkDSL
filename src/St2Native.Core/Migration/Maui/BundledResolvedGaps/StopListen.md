# Migration gap — StopListen

- **Category:** `Other`
- **Source:** `OfflineSpeechToTextViewModel` / `SpeechToTextViewModel.StopListenAsync`
- **Message:** Unsupported `await speechToText.StopListenAsync(token)`.
- **Status:** Resolved (bundled SmallSharp catalog). Complements bundled `StartListen.md`.

## Implemented Smalltalk

```smalltalk
#stopListen -> [
    | next |
    SpeechToText stop.
    next := model at: #status putImmutable: 'Stopping…'.
    next at: #state putImmutable: 'Stopping'
].
```

## Host / emitter notes

- `SpeechToText stop` asks the host to end audio; the active `#speechListen` Task still resolves with the final transcript → `#speechCompleted`.
