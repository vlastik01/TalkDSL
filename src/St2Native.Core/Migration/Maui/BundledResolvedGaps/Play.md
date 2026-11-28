# Migration gap — Play

- **Category:** `Other`
- **Source:** `SpeechToTextViewModel.Play` (`CancellationTokenSource` + `SpeakAsync`)
- **Message:** Unsupported timeout token + TTS await.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#play -> [
    | next spoken |
    spoken := (model at: #recognitionText) asString.
    spoken := (spoken == '') ifTrue: [ 'Welcome to .NET MAUI Community Toolkit!' ] ifFalse: [ spoken ].
    next := model at: #status putImmutable: ('Speak: ' , spoken).
    next at: #state putImmutable: 'Playing (MVP noop)'
].
```

## Host / emitter notes

- Real `TextToSpeech` via Platforms/*.st later; button keeps working in Live Desktop via status text.