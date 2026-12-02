# Migration gap — SpeechCompleted

- **Category:** `Other`
- **Source:** `SpeechToText` / `OfflineSpeechToText` RecognitionResultCompleted
- **Message:** Final transcript from Live SpeechToText host.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#speechCompleted -> [
    | next text |
    text := ((msg at: #text) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #text) asString ].
    (text = '') ifTrue: [ text := 'Welcome to .NET MAUI Community Toolkit!' ].
    next := model at: #recognitionText putImmutable: text.
    next := next at: #isWaitingForSpeech putImmutable: false.
    next := next at: #canStopListenExecute putImmutable: false.
    next := next at: #canStartListenExecute putImmutable: true.
    next := next at: #state putImmutable: 'Idle'.
    next at: #status putImmutable: 'Listen completed'
].
```

## Host / emitter notes

- Dispatched from `SpeechToText startLocale:onDevice:` Task `onSuccess`.
- Also add `#sampleMsg -> [ self update: (msg at: #msg) model: model ]` when the page is hosted under AppShell.
