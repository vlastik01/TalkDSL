# Migration gap — StartListen

- **Category:** `Other`
- **Source:** `OfflineSpeechToTextViewModel.StartListen` / `SpeechToTextViewModel`
- **Message:** Unsupported `await ArePermissionsGranted` + STT start.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#startListen -> [
    | next locale onDevice |
    locale := ((model at: #currentLocale) == nil) ifTrue: [ 'en-US' ] ifFalse: [ (model at: #currentLocale) asString ].
    (locale = '') ifTrue: [ locale := 'en-US' ].
    onDevice := (model at: #onDeviceRecognition) == true.
    next := model at: #canStartListenExecute putImmutable: false.
    next := next at: #canStopListenExecute putImmutable: true.
    next := next at: #isWaitingForSpeech putImmutable: true.
    next := next at: #state putImmutable: 'Listening'.
    next := next at: #recognitionText putImmutable: 'Begin speaking…'.
    next := next at: #status putImmutable: 'Listen started'.
    next withCmd: ((SpeechToText startLocale: locale onDevice: onDevice)
        toCmdKey: #speechListen
        onSuccess: [ :text | #{ #type -> #sampleMsg. #msg -> #{ #type -> #speechCompleted. #text -> text } } ]
        onError: [ :err | #{ #type -> #sampleMsg. #msg -> #{ #type -> #speechFailed. #error -> err } } ])
].
```

## Host / emitter notes

- Live / desktop host registers `StTask.SpeechListenAsyncHost` → macOS `LiveSpeechHelper` (SFSpeechRecognizer).
- Set `#onDeviceRecognition -> true` for OfflineSpeechToText pages; `false` for online SpeechToText.
- Partials arrive as `#speechPartial` via `StTask.SpeechPartialSink`.
