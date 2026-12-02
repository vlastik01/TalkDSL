# Migration gap — StartListen

- **Category:** `Other`
- **Source:** `OfflineSpeechToTextViewModel.StartListen` / `SpeechToTextViewModel`
- **Message:** Unsupported `await ArePermissionsGranted` + STT start.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#startListen -> [
    | next |
    next := model at: #canStartListenExecute putImmutable: false.
    next := next at: #canStopListenExecute putImmutable: true.
    next := next at: #isWaitingForSpeech putImmutable: true.
    next := next at: #state putImmutable: 'Listening'.
    next := next at: #recognitionText putImmutable: 'Listening…'.
    next at: #status putImmutable: 'Listen started'
].
```

## Host / emitter notes

- Live desktop simulates listen state; no native STT required for gallery demo.
