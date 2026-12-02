# Migration gap — SpeechPartial

- **Category:** `Other`
- **Source:** `SpeechToText` RecognitionResultUpdated
- **Message:** Partial transcript from Live SpeechToText host.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#speechPartial -> [
    | next text |
    text := ((msg at: #text) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #text) asString ].
    next := model at: #recognitionText putImmutable: text.
    next := next at: #isWaitingForSpeech putImmutable: false.
    next at: #state putImmutable: 'Listening'
].
```

## Host / emitter notes

- Live host `StTask.SpeechPartialSink` dispatches `#{ #type -> #sampleMsg. #msg -> #{ #type -> #speechPartial. #text -> … } }`.
