# Migration gap — StartListen

- **Category:** `Other`
- **Source:** `OfflineSpeechToTextViewModel.StartListen` (`await ArePermissionsGranted`)
- **Message:** Unsupported permission await local.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Treat permission as granted in MVP; flip listening flags like the partial migration.

```smalltalk
"In update:model:"
#startListen -> [
    | next |
    next := model.
    next := next at: #canStartListenExecute putImmutable: false.
    next := next at: #canStopListenExecute putImmutable: true.
    next := next at: #isWaitingForSpeech putImmutable: true.
    next := next at: #recognitionText putImmutable: 'Listening…'.
    next at: #status putImmutable: 'Listen started (permissions assumed granted)'
].

#stopListen -> [
    | next |
    next := model.
    next := next at: #isWaitingForSpeech putImmutable: false.
    next := next at: #canStopListenExecute putImmutable: false.
    next at: #canStartListenExecute putImmutable: true
].
```

## Host / emitter notes

- Real STT + permissions via Platforms/*.st or interop when needed.
- Disable start/stop buttons from `#canStartListenExecute` / `#canStopListenExecute`.