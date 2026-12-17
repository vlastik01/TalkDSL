# Migration gap — Slider

- **Category:** `Other`
- **Source:** MAUI `Slider` on behavior / converter pages
- **Message:** No first-class `Slider` widget; placeholder Label emitted.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `Slider_*` share subject.

## Implemented Smalltalk

MAUI `Slider` → first-class TalkDSL `Slider` with `value:` / `min:` / `max:` / `onChange:`.

```smalltalk
"In init"
#sliderValue -> 0.5.
#redSliderValue -> 0.5.

"In update:model:"
#setSliderValue -> [
    model at: #sliderValue putImmutable: (msg at: #value)
].
#setRedSliderValue -> [
    model at: #redSliderValue putImmutable: (msg at: #value)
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

- Live and the desktop host thicken the Fluent slider track toward the MAUI bar after `SliderAccentTrack` paints MinimumTrackColor and MaximumTrackColor.

- Live + desktop hosts implement `Slider` (Avalonia `Slider`).
- Multiple bound sliders use distinct keys (`#redSliderValue`, etc.) via `sliderKey:`.
- ControlGallery `x:Reference` Value label → see `SliderValueLabel.md`.
- See also `CompareConverter.md` for CompareConverter-driven Label chrome.
- Implicit `MinimumTrackColor` / `ThumbColor` expand to `foregroundColor:` (`Light=#512BD4`). `MaximumTrackColor` expands to `backgroundColor:` (`Light=#948EA8`). Live paints Fluent `SliderTrackValueFill` / `SliderThumbBackground` / `SliderTrackFill`. HSL/RGB color selectors recompute the swatch; see `HslColorSelector.md` and `RgbColorSelector.md`.
