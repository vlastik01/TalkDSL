# Migration gap — BoxView

- **Category:** `Other`
- **Source:** MAUI `BoxView`
- **Message:** Colored rectangle (Color / CornerRadius / size) must paint on Live.
- **Status:** Resolved (bundled TalkDSL catalog + `TalkDSLMvuEmitter` Card composition).

## Implemented Smalltalk

MAUI `BoxView` with `Color` (hex, named, or `{StaticResource …}`) → filled `Card` (not empty `Spacer`):

```smalltalk
add: (Card new
    backgroundColor: '#0284C7';
    cornerRadius: 24;
    width: 150;
    height: 150;
    padding: 0;
    borderThickness: 0;
    alignment: #center;
    verticalAlignment: #center;
    yourself);
```

Zero-size placeholders (`HeightRequest="0"`) stay `Spacer` so Auto grid rows stay tight.

## Host / emitter notes

- `HasSolidBoxFill` treats any `Color` attribute or `{Binding Color}` as a fill (including StaticResource markup). Bound color selectors emit `backgroundColor: (model at: #color)`.
- Live/desktop `Spacer` also honors `backgroundColor:` + size when present (legacy emits).
- Do not leave ControlGallery BoxViewDemo as a colorless Spacer.
