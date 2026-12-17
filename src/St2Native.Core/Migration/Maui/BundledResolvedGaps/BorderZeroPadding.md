# Migration gap — MAUI Border default Padding

- **Category:** `Layout`
- **Source:** MAUI `Border` with no `Padding`, wrapping an `Image`
- **Message:** Live Card applied the unsized default padding of 16. The flag sat inset with square corners inside a rounded frame. MAUI Border clips the image to `StrokeShape`.
- **Status:** Resolved (Border without Padding emits `padding: 0`; Card `ClipToBounds` keeps the rounded clip).

## Implemented Smalltalk

```smalltalk
^ Card new
    padding: 0;
    cornerRadius: 8;
    alignment: #center;
    add: (Image new source: 'flag.png'; width: 100; yourself);
    yourself
```

## Host / emitter notes

- MAUI `Border` Padding defaults to 0. Remigrate emits `padding: 0` when the Border has no Padding.
- Live and desktop Card clip children to `cornerRadius:`, so a width-only flag keeps the bitmap aspect and the rounded outline.
