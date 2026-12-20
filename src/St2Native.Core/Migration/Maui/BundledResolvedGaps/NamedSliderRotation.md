# Migration gap — NamedSliderRotation

- **Category:** `Other`
- **Source:** MAUI Slider `x:Name` bound to Label/BoxView `Rotation` or `Scale`
- **Message:** BindingContext `x:Reference`, inherited BindingContext, `Source={x:Reference}`, and code-behind `SetBinding` were left unbound.
- **Status:** Resolved (bundled TalkDSL catalog + `TalkDSLMvuEmitter` named-slider source).

## Implemented Smalltalk

A named Slider that is the binding source of `Rotation` or `Scale` stores `#sliderValue`. The target view emits `rotation:` or `scale:` from that key. The slider starts at the XAML `Value`, otherwise 0.

```smalltalk
"In init"
#sliderValue -> 0.

"In update:model:"
#setSliderValue -> [
    model at: #sliderValue putImmutable: (msg at: #value)
].

"In view:dispatch:"
add: (Label new
    text: 'TEXT';
    rotation: (model at: #sliderValue);
    yourself);
add: (Slider new
    value: (model at: #sliderValue);
    min: 0;
    max: 360;
    onChange: [ :val | dispatch value: #{ #type -> #setSliderValue. #value -> val } ];
    sliderKey: #sliderValue;
    yourself).
```

- Live / desktop / Swift / Kotlin apply `rotation:` and `scale:` on views. Image rotation stays on the image.
