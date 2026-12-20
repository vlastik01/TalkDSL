# Migration gap — ReverseOpacityBinding

- **Category:** `Other`
- **Source:** MAUI `Slider.Value` bound TwoWay to `Label.Opacity`
- **Message:** Slider started at 0 and the label opacity stayed unbound.
- **Status:** Resolved (bundled TalkDSL catalog + `TalkDSLMvuEmitter` reverse opacity binding).

## Implemented Smalltalk

MAUI `Label.Opacity` defaults to 1. The slider binds `value:` to `#opacity`, and the named label binds `opacity:` to the same key.

```smalltalk
"In init"
#opacity -> 1.

"In update:model:"
#setOpacity -> [
    model at: #opacity putImmutable: (msg at: #value)
].

"In view:dispatch:"
add: (Label new
    text: 'TEXT';
    opacity: (model at: #opacity);
    yourself);
add: (Slider new
    value: (model at: #opacity);
    min: 0;
    max: 1;
    onChange: [ :val | dispatch value: #{ #type -> #setOpacity. #value -> val } ];
    sliderKey: #opacity;
    yourself).
```
