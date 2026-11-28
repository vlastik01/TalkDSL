# Migration gap — Slider

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/StatusBarBehaviorPage.xaml:99`
- **Message:** MAUI control <Slider> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/Slider.md`; apply in Shared `CommunityToolkitMauiSample.st` — `CompareConverterPageApp` / `StatusBarBehaviorPageApp` (`#bumpSlider`)). Sibling `Slider_*` gaps share subject.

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

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/Slider.md` when remigrating other projects.
