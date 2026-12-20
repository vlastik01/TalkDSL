# Migration gap — Ellipse

- **Category:** `Shapes`
- **Source:** MAUI `Ellipse` (`Fill`, `Stroke`, `StrokeThickness`, `WidthRequest` / `HeightRequest`)
- **Message:** Display an ellipse or circle, filled or outlined.
- **Status:** Resolved (catalog `Ellipse` + Live `BuildEllipseControl`).

## Implemented Smalltalk

```smalltalk
Ellipse new
  width: 150;
  height: 50;
  fill: '#7C5CFF';
  alignment: #center;
  yourself.

Ellipse new
  width: 150;
  height: 150;
  stroke: '#F43F5E';
  strokeThickness: 4;
  alignment: #center;
  yourself.
```

## Host / emitter notes

- **HOST_PARITY: EllipseShape** — do **not** remigrate as `Card` + `cornerRadius:` (pill look). Use `Ellipse` `fill:` / `stroke:`.
- Radial StageGlow ellipses may still emit Card + `fillKind: #radial`.
- Hero banner ellipses emit `Ellipse` inside an `Overlay` with `alignment:`, `verticalAlignment:`, and `margin:`.
