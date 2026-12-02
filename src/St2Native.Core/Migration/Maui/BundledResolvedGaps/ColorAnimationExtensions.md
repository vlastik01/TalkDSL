# Migration gap — ColorAnimationExtensions

- **Category:** `Other`
- **Source:** `ColorAnimationExtensionsPage` code-behind `BackgroundColorTo` / `TextColorTo`
- **Message:** Imperative color animation Clicked handler.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#animate -> [
    | next metrics name ms rate easing |
    name := (model at: #selectedColor) asString.
    (name = '') ifTrue: [ name := 'DarkGreen' ].
    ms := (model at: #durationMs) asString asInteger.
    (ms < 1) ifTrue: [ ms := 1500 ].
    rate := (model at: #rateMs) asString asInteger.
    (rate < 1) ifTrue: [ rate := 16 ].
    easing := (model at: #selectedEasing) asString.
    (easing = '') ifTrue: [ easing := 'Linear' ].
    metrics := name colorConverterMetrics.
    next := model at: #animTargetHex putImmutable: (metrics at: #hex).
    next := next at: #animTargetTextHex putImmutable: (metrics at: #colorForTextHex).
    next := next at: #animMs putImmutable: ms.
    next := next at: #animRate putImmutable: rate.
    next := next at: #animEasing putImmutable: easing.
    next := next at: #status putImmutable: ('Animating… (' , easing , ', ' , ms asString , 'ms)').
    next withCmd: (Cmd batch: #(
        (Cmd animate: #colorBorder)
        (Cmd animate: #colorDescription)
        (Cmd delay: ms key: #colorAnim msg: #{ #type -> #sampleMsg. #msg -> #animateDone })
    ))
].

#animateDone -> [
    | next metrics name hex textHex |
    name := (model at: #selectedColor) asString.
    (name = '') ifTrue: [ name := 'DarkGreen' ].
    metrics := name colorConverterMetrics.
    hex := metrics at: #hex.
    textHex := metrics at: #colorForTextHex.
    next := model at: #borderBackground putImmutable: hex.
    next := next at: #labelColor putImmutable: textHex.
    next := next at: #descriptionColor putImmutable: hex.
    next := next at: #animTargetHex putImmutable: ''.
    next at: #status putImmutable: ('Animated to ' , name)
].
```

## Host / emitter notes

- Live host `#colorTo` tweens `Background` / `Foreground` with easing + rate (MAUI `BackgroundColorTo` / `TextColorTo`).
- Register `animationKey:` + `animate:` (`Anim backgroundColorTo:…` / `textColorTo:…`), then `Cmd animate:`.
- Do not snap `#borderBackground` in `#animate` — only commit final colors in `#animateDone` so the tween is visible.
- After `#animateDone`, re-randomize Color/Easing pickers (`list atRandom`) like MAUI `SetPickersRandomValue` so the next Animate always tweens to a new target.
- MAUI `Picker` for Color / Easing → TalkDSL `Picker new` (not ListView).
