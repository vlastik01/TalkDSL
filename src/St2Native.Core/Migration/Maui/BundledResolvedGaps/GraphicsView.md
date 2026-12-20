# Migration gap — GraphicsView

- **Category:** `Shapes`
- **Source:** MAUI `GraphicsView` + `IDrawable` (ControlGallery `GraphicsDrawable` analog clock)
- **Message:** Draw 2D graphics on a canvas (live clock hands from `DateTime.Now`).
- **Status:** Resolved (catalog `GraphicsView` + Live `BuildGraphicsViewControl` / `AnalogClockControl`).

## Implemented Smalltalk

```smalltalk
GraphicsView new
  width: 300;
  height: 300;
  drawable: #clock;
  alignment: #center;
  verticalAlignment: #center;
  yourself.
```

## Host / emitter notes

- **HOST_PARITY: GraphicsViewAnalogClock** — do **not** remigrate as circular Card + `"12:00"` Label.
- Live wraps the clock in a Stretch Grid inside the Card; the 300×300 canvas stays Center (do not Stretch the sized canvas).
- Avalonia draw matrix must be `Scale * Translation` (MAUI Translate-then-Scale). `Translation * Scale` packs the face bottom-right.
- Host ticks every ~100ms so hands track wall clock without MVU rebuilds.
