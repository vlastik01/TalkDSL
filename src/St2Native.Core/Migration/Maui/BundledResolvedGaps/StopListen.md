# Migration gap — StopListen

- **Category:** `Other`
- **Source:** `OfflineSpeechToTextViewModel` / `SpeechToTextViewModel.StopListenAsync`
- **Message:** Unsupported `await speechToText.StopListenAsync(token)`.
- **Status:** Resolved (bundled SmallSharp catalog). Complements bundled `StartListen.md`.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#stopListen -> [
    | next |
    next := model.
    next := next at: #isWaitingForSpeech putImmutable: false.
    next := next at: #canStopListenExecute putImmutable: false.
    next := next at: #canStartListenExecute putImmutable: true.
    next at: #status putImmutable: 'Listen stopped (MVP noop)'
].
```

## Host / emitter notes

- No native STT teardown in MVP; flip the same flags as `StartListen.md`.
- `#stopListenWithCanceledToken` can set status text only for the canceled-token sample.