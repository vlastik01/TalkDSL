# Migration gap — ColorAnimationExtensions

- **Category:** `Other`
- **Source:** `ColorAnimationExtensionsPage` code-behind `BackgroundColorTo` / `TextColorTo`
- **Message:** Imperative color animation Clicked handler.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#animateDone -> [
    | next metrics name |
    name := (model at: #selectedColor) asString.
    (name = '') ifTrue: [ name := 'DarkGreen' ].
    metrics := name colorConverterMetrics.
    next := model at: #borderBackground putImmutable: (metrics at: #hex).
    next := next at: #labelColor putImmutable: (metrics at: #colorForTextHex).
    next := next at: #descriptionColor putImmutable: (metrics at: #hex).
    next at: #status putImmutable: ('Animated to ' , name)
].

#button_Clicked -> [
    | next metrics name |
    name := (model at: #selectedColor) asString.
    (name = '') ifTrue: [ name := 'DarkGreen' ].
    metrics := name colorConverterMetrics.
    next := model at: #borderBackground putImmutable: (metrics at: #hex).
    next := next at: #labelColor putImmutable: (metrics at: #colorForTextHex).
    next at: #status putImmutable: ('Animated to ' , name)
].
```

## Host / emitter notes

- MAUI `Picker` for Color / Easing must emit TalkDSL `Picker new` (ComboBox), never a full `ListView` of color names.
- Reuse `colorConverterMetrics` (ColorsConverter helpers). Live applies target colors on `#animate` and confirms via delayed `#animateDone`.
