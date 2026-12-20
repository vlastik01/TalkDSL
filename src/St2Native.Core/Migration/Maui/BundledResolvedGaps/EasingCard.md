# Migration gap — EasingCard

- **Category:** `Other`
- **Source:** Animations sample `EasingCard` (`ContentView` + Path curve + tap TranslateTo + double-tap editor)
- **Message:** Sample gallery control — first-class TalkDSL `EasingCard` + `Path` + `EasingTrack`.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Emitter stand-in (no hollow `#todoGap`):

```smalltalk
EasingCard new
    title: 'BounceIn';
    easing: #BounceIn;
    pathData: 'M1 84l…';
    pathStroke: '#EC4899';
    width: 140;
    height: 140;
    onDoubleTap: [ dispatch value: #{ #type -> #openEasingEditor. #title -> 'BounceIn'. #easing -> 'BounceIn'. #pathData -> '…'. #pathStroke -> '#EC4899' } ];
    yourself
```

Gallery update branches (emitted when page hosts `EasingCard`):

```smalltalk
#openEasingEditor -> [
    | next |
    next := model at: #showEditor putImmutable: true.
    next := next at: #editorTitle putImmutable: ((msg at: #title) asString).
    next := next at: #editorEasing putImmutable: ((msg at: #easing) asString).
    next := next at: #editorPathData putImmutable: ((msg at: #pathData) asString).
    next := next at: #editorPathStroke putImmutable: ((msg at: #pathStroke) asString).
    next := next at: #isPlaying putImmutable: false.
    next := next at: #duration putImmutable: 2500.
    next := next at: #rate putImmutable: 16.
    next at: #isLooping putImmutable: false
].

#closeEasingEditor -> [
    | next |
    next := model at: #showEditor putImmutable: false.
    next := next at: #isPlaying putImmutable: false.
    next at: #resetEpoch putImmutable: (((model at: #resetEpoch) asInteger) + 1)
].

#playEasing -> [
    | next playing |
    playing := (model at: #isPlaying) == true.
    playing ifTrue: [
        next := model at: #isPlaying putImmutable: false.
        ^ next at: #resetEpoch putImmutable: (((model at: #resetEpoch) asInteger) + 1)
    ].
    next := model at: #isPlaying putImmutable: true.
    next at: #playEpoch putImmutable: (((model at: #playEpoch) asInteger) + 1)
].

#resetEasing -> [
    | next |
    next := model at: #isPlaying putImmutable: false.
    next at: #resetEpoch putImmutable: (((model at: #resetEpoch) asInteger) + 1)
].

#easingPlayDone -> [
    ((model at: #isLooping) == true)
        ifTrue: [ model ]
        ifFalse: [ model at: #isPlaying putImmutable: false ]
].
```

## Host / emitter notes

- `TalkDSLMvuEmitter.EmitEasingCard` → `EasingCard` with child `Path.Data` / stroke + `onDoubleTap:` → `#openEasingEditor`.
- Gallery `FlexLayout Wrap` remigrates to `WrapStack`; `FlexLayout.Basis="100%"` section headers split Built-in / Custom rows.
- `{x:Static MaterialIcons.TouchApp}` → Unicode stand-in `👆` (Live has no Material Icons font).
- Gallery view wraps with inline editor (`Path` + `EasingTrack` + Play/Reset/Duration/Rate/Loop).
- Live: `BuildEasingCardControl` (curve, axis/box tap preview, double-tap), `BuildPathControl`, `BuildEasingTrackControl` (horizontal tile + pacer).
- Desktop: Path + EasingCard chrome; track is a static stand-in until desktop play parity lands.
