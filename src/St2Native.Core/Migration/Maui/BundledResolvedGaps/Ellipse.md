# Migration gap — Ellipse

- **Category:** `Other`
- **Source:** MAUI `Ellipse` shapes
- **Message:** No first-class `Ellipse` widget in MVP; placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `Ellipse_*` share subject.

## Implemented Smalltalk

```smalltalk
"In view:dispatch: (replaces placeholder Label)"
add: (Card new
    width: 48;
    height: 48;
    cornerRadius: 24;
    backgroundColor: '#2196F3';
    alignment: #center;
    yourself).
```

## Host / emitter notes

- Compose with `Card` + equal `width:`/`height:` + `cornerRadius:` ≈ half size.
- Optional later: `Ellipse` widget or Skia host; no Platforms/*.st for touch samples.