# Migration gap — Slider

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Converters/CompareConverterPage.xaml`
- **Message:** No first-class `Slider` widget; placeholder Label emitted.
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/Slider.md`; apply in Shared — `CompareConverterPageApp` / `StatusBarBehaviorPageApp`). Sibling `Slider_*` gaps share subject.

## Implemented Smalltalk

```smalltalk
"In init — CompareConverterPageApp / StatusBarBehaviorPageApp"
#sliderValue -> 0.5.

"In update:model:"
#setSliderValue -> [
    model at: #sliderValue putImmutable: (msg at: #value)
].

"In view:dispatch:"
add: (Slider new
    value: (model at: #sliderValue);
    min: 0;
    max: 10;
    onChange: [ :val | dispatch value: #{ #type -> #setSliderValue. #value -> val } ];
    yourself).
```

## Host / emitter notes

Live hosts first-class `Slider`. See `CompareConverter.md` for green/red + True/False CompareConverter wiring.
