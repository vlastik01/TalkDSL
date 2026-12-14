# Migration gap — SliderValueLabel

- **Category:** `Other`
- **Source:** MAUI ControlGallery `SliderDemoPage` (`x:Reference` Slider `Value` + StringFormat)
- **Message:** Unbound Slider stayed at `value: 0` with no `onChange:`; label never updated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
"In init"
#value -> 0.

"In update:model:"
#setValue -> [
    model at: #value putImmutable: (msg at: #value)
].

"In view:dispatch:"
add: (Slider new
    value: (model at: #value);
    min: 0;
    max: 100;
    sliderKey: #value;
    onChange: [ :val | dispatch value: #{ #type -> #setValue. #value -> val } ];
    yourself);
add: (Label new
    text: ('Slider value is ', ((model at: #value) asFixed1));
    yourself);
```

## Host / emitter notes

- `MauiProjectScanner` / `TalkDSLMvuEmitter` detect `x:Reference` + `Path=Value` + `Slider value is` StringFormat.
- `asFixed1` implements MAUI `{0:F1}`.
- Live retains the Avalonia Slider via `sliderKey:` while dragging so the label can update without dropping capture.
