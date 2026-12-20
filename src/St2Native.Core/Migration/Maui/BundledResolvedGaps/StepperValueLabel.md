# Migration gap — StepperValueLabel

- **Category:** `Other`
- **Source:** MAUI ControlGallery `StepperDemoPage` (`x:Reference` Stepper `Value` + StringFormat)
- **Message:** Unbound Stepper stayed at `value: 0` with no `onChange:`; label never updated.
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
add: (Stepper new
    value: (model at: #value);
    min: 0;
    max: 10;
    increment: 0.1;
    onChange: [ :val | dispatch value: #{ #type -> #setValue. #value -> val } ];
    yourself);
add: (Label new
    text: ('Stepper value is ', ((model at: #value) asFixed1));
    yourself);
```

## Host / emitter notes

- Same `#value` / `#setValue` / `asFixed1` pattern as `SliderValueLabel.md`.
- `MauiProjectScanner` / `TalkDSLMvuEmitter` detect `x:Reference` + `Path=Value` + `Stepper value is`.
