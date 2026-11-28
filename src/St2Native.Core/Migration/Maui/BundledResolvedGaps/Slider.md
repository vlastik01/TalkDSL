# Migration gap — Slider

- **Category:** `Other`
- **Source:** MAUI `Slider` on behavior / converter pages
- **Message:** No first-class `Slider` widget; placeholder Label emitted.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `Slider_*` share subject.

## Implemented Smalltalk

`Slider` → `HorizontalStack` stepper (`−` / value `Label` / `+`) with `#sliderValue` in `[0..1]` or `[0..100]`.

```smalltalk
"In init — CompareConverterPageApp / StatusBarBehaviorPageApp"
#sliderValue -> 0.5.
#redSliderValue -> 0.5.

"In update:model:"
#bumpSlider -> [
    | delta next |
    delta := (msg at: #value) asNumber.
    next := ((model at: #sliderValue) asNumber + delta) min: 1 max: 0.
    model at: #sliderValue putImmutable: next
].
#setSliderValue -> [
    model at: #sliderValue putImmutable: (msg at: #value)
].

"In view:dispatch:"
add: (HorizontalStack new spacing: 12;
    add: (Button new text: '−'; onTap: [ dispatch value: #{ #type -> #bumpSlider. #value -> -0.05 } ]; yourself);
    add: (Label new text: (model at: #sliderValue) asString; alignment: #center; yourself);
    add: (Button new text: '+'; onTap: [ dispatch value: #{ #type -> #bumpSlider. #value -> 0.05 } ]; yourself);
    yourself);
```

## Host / emitter notes

- Prefer declarative stepper over Platforms/*.st slider host.
- Multiple bound sliders use distinct keys (`#redSliderValue`, etc.).