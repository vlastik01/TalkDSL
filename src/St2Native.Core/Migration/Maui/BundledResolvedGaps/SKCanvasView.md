# Migration gap — SKCanvasView

- **Category:** `Other`
- **Source:** SkiaSharp.Views.Forms `SKCanvasView` overlay (AR detection boxes)
- **Message:** MAUI control `<SKCanvasView>` does not have a direct built-in TalkDSL widget.
- **Status:** Resolved (bundled TalkDSL catalog + emitter stand-in). Sibling `SKCanvasView_*` gaps share subject.

## Implemented Smalltalk

SkiaSharp `SKCanvasView` paints on top of a camera preview. TalkDSL keeps a transparent overlay so the camera (or page) stays visible. Detection drawing is host work; the page still shows recommended products.

```smalltalk
add: (Card new padding: 0; borderThickness: 0; backgroundColor: #transparent; yourself).
```

## Host / emitter notes

- `TalkDSLMvuEmitter` maps `<SKCanvasView>` to a transparent `Card` (no placeholder Label).
- Pair with `CameraView` when the page also hosts a camera `ContentPresenter`.
