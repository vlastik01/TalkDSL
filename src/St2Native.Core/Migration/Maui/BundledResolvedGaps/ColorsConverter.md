# Migration gap — ColorsConverter

- **Category:** `Other`
- **Source:** `ColorsConverterPage` Picker + `ColorTo*Converter` bindings / code-behind `HandleSelectedIndexChanged`
- **Message:** Picker ItemsSource from `typeof(Colors)` + ColorTo* converters not lowered from XAML alone.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#selectColor -> [
    | next name metrics |
    name := (msg at: #value) asString.
    metrics := name colorConverterMetrics.
    next := model at: #selectedColor putImmutable: name.
    next := next at: #metrics putImmutable: metrics.
    next at: #backgroundColor putImmutable: (metrics at: #hex)
].
#openColorPicker -> [
    | next |
    next := model at: #pickerDraft putImmutable: (model at: #selectedColor).
    next at: #isPickerOpen putImmutable: true
].
#confirmColorPicker -> [
    | next name metrics |
    name := (model at: #pickerDraft) asString.
    metrics := name colorConverterMetrics.
    next := model at: #selectedColor putImmutable: name.
    next := next at: #metrics putImmutable: metrics.
    next := next at: #backgroundColor putImmutable: (metrics at: #hex).
    next at: #isPickerOpen putImmutable: false
].
```

## Host / emitter notes

- Interpreter: `'' mauiColorNames` (MAUI `Colors` field names) and `colorName colorConverterMetrics` (ColorToRgb/CMYK/HSL/…).
- Emitter: MAUI `Picker` → `ListView` on `#colorNames` / `#selectedColor` with `#selectColor`.
- BoxView preview uses `#backgroundColor`; Live `Overlay` + `ModalLayer` optional for dropdown UX.
