# Migration gap — RgbColorSelector

- **Category:** `Other`
- **Source:** MAUI `RgbColorViewModel` + `FloatToIntConverter`
- **Message:** BindingContext `Color="Gray"` plus Red/Green/Blue sliders and hex labels.
- **Status:** Resolved (bundled TalkDSL catalog + `TalkDSLMvuEmitter` color-selector seeds/setters).

## Implemented Smalltalk

```smalltalk
"In init"
#color -> '#808080'.
#name -> 'Gray'.
#red -> 0.5019608.
#green -> 0.5019608.
#blue -> 0.5019608.

"In update:model:"
#setRed -> [
    | next color |
    color := ('' hexFromRgb: (msg at: #value) green: (model at: #green) blue: (model at: #blue)).
    next := model at: #red putImmutable: (color rgbRed).
    next := next at: #green putImmutable: (color rgbGreen).
    next := next at: #blue putImmutable: (color rgbBlue).
    next := next at: #color putImmutable: color.
    next at: #name putImmutable: (color nearestColorName)
].
#setGreen -> [
    | next color |
    color := ('' hexFromRgb: (model at: #red) green: (msg at: #value) blue: (model at: #blue)).
    next := model at: #red putImmutable: (color rgbRed).
    next := next at: #green putImmutable: (color rgbGreen).
    next := next at: #blue putImmutable: (color rgbBlue).
    next := next at: #color putImmutable: color.
    next at: #name putImmutable: (color nearestColorName)
].
#setBlue -> [
    | next color |
    color := ('' hexFromRgb: (model at: #red) green: (model at: #green) blue: (msg at: #value)).
    next := model at: #red putImmutable: (color rgbRed).
    next := next at: #green putImmutable: (color rgbGreen).
    next := next at: #blue putImmutable: (color rgbBlue).
    next := next at: #color putImmutable: color.
    next at: #name putImmutable: (color nearestColorName)
].

"In view:dispatch:"
text: ('Red = ', ((((model at: #red) asNumber) doubleToIntRatio: 255) asHex2)).
```

## Host / emitter notes

- `FloatToIntConverter` multiplies the 0..1 channel by `ConverterParameter` 255.
- `StringFormat='{0:X2}'` lowers to `asHex2`.
- `Label.Text` property-element bindings, including `Binding.ConverterParameter`, are harvested.
- Bound BoxView fill and Slider theme colors follow `HslColorSelector.md`.
