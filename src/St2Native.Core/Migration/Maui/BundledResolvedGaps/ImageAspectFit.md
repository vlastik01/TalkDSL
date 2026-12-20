# Image AspectFit fills the layout cell

- **Status:** Resolved — MAUI `Image Aspect="AspectFit"` emits `aspectFit`. Hosts letterbox the bitmap and, when the image has no `width:` / `height:`, fill the parent cell instead of the 56px thumbnail default.
- **Message:** Unsized AspectFit images collapsed to a 56×56 thumbnail, so Home `be_green.png` stayed tiny.

## Implemented Smalltalk

```smalltalk
Image new
    source: 'be_green.png';
    aspectFit
```

## Host / emitter notes

- Live `BuildImageControl` and the desktop emitter leave width/height unset and stretch Uniform.
- Kotlin uses `fillMaxWidth` + `fillMaxHeight` with `ContentScale.Fit`.
- Swift uses `scaledToFit` with `maxWidth` / `maxHeight` infinity.
- Images that already set `height:` (service icons) keep that size.
