# Migration gap — ChangeStateWithAnimation

- **Category:** `Other`
- **Source:** `StateContainerPage.ChangeStateWithFadeAnimation` / `ChangeStateWithCustomAnimation`
- **Message:** Unsupported C# statement / StateContainer animation APIs
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

MAUI animates `GridWithAnimation` (the color button grid): fade/scale **out**, swap
`ReplaceGrid`, then fade/scale **in**. TalkDSL mirrors that with `animationKey:` +
`Cmd animate:` on the grid — **not** `animateOnTap:` on the blue action buttons.

```smalltalk
#changeStateWithFadeAnimation -> [
    | next |
    ((model at: #canAnimationStateChange) == false) ifTrue: [ ^ model ].
    next := model at: #canAnimationStateChange putImmutable: false.
    next := next at: #animationKind putImmutable: 'fade'.
    next := next at: #animationPhase putImmutable: 'out'.
    next := next at: #status putImmutable: 'Fade animation…'.
    next withCmd: (Cmd batch: #(
        (Cmd animate: #animationGrid)
        (self sampleDelay: 250 key: #animGrid msg: #animationGridAfterOut)
    ))
].
#changeStateWithCustomAnimation -> [
    | next |
    ((model at: #canAnimationStateChange) == false) ifTrue: [ ^ model ].
    next := model at: #canAnimationStateChange putImmutable: false.
    next := next at: #animationKind putImmutable: 'custom'.
    next := next at: #animationPhase putImmutable: 'out'.
    next := next at: #status putImmutable: 'Custom animation…'.
    next withCmd: (Cmd batch: #(
        (Cmd animate: #animationGrid)
        (self sampleDelay: 100 key: #animGrid msg: #animationGridAfterOut)
    ))
].
#animationGridAfterOut -> [
    | next cur label |
    cur := (model at: #animationGridState) asString.
    next := (cur == 'ReplaceGrid')
        ifTrue: [ model at: #animationGridState putImmutable: '' ]
        ifFalse: [ model at: #animationGridState putImmutable: 'ReplaceGrid' ].
    next := next at: #animationPhase putImmutable: 'in'.
    label := (((model at: #animationKind) asString) == 'custom')
        ifTrue: [ 'Custom animation → ' ]
        ifFalse: [ 'Fade animation → ' ].
    next := next at: #status putImmutable: (label , ((next at: #animationGridState) asString)).
    next withCmd: (Cmd batch: #(
        (Cmd animate: #animationGrid)
        (self sampleDelay: 250 key: #animGrid msg: #animationGridAfterIn)
    ))
].
#animationGridAfterIn -> [
    | next |
    next := model at: #animationPhase putImmutable: ''.
    next := next at: #animationKind putImmutable: ''.
    next at: #canAnimationStateChange putImmutable: true
].
```

View: wrap the color grid / replacement with `animationKey: #animationGrid` and
`animate:` from phase (`Anim fadeTo:` / `Anim scaleTo:from:ms:`). Action buttons only
`onTap:` + `enabled: (model at: #canAnimationStateChange)`.

## Host / emitter notes

- Host plays `#fadeTo` and `#scaleTo` with optional `#from` (snap then tween).
- Prefer declarative MVU in `StateContainerPageApp` over Platforms/*.st.
- Do not leave handlers that mutate `#noAnimateState` with no view binding.
