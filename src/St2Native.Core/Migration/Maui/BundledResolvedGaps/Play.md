# Migration gap — Play

- **Category:** `Other`
- **Source:** `SpeechToTextViewModel.Play` (`CancellationTokenSource` + `SpeakAsync`)
- **Message:** Unsupported timeout token + TTS await.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#play -> [
    | next spoken |
    spoken := (model at: #recognitionText) asString.
    spoken := (spoken = '') ifTrue: [ 'Welcome to .NET MAUI Community Toolkit!' ] ifFalse: [ spoken ].
    next := model at: #status putImmutable: ('Speak: ' , spoken).
    next := next at: #state putImmutable: 'Playing'.
    next withCmd: ((TextToSpeech speak: spoken)
        toCmdKey: #speak
        onSuccess: [ :_ | #{ #type -> #sampleMsg. #msg -> #{ #type -> #speakDone } } ]
        onError: [ :err | #{ #type -> #sampleMsg. #msg -> #{ #type -> #speechFailed. #error -> err } } ])
].
```

## Host / emitter notes

- Live host registers `StTask.SpeakAsyncHost` (macOS `say`).
