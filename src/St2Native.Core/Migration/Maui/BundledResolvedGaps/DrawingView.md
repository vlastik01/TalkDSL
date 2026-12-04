# Migration gap — DrawingView

- **Category:** `Views`
- **Source:** MAUI CommunityToolkit `<DrawingView>` (also referred to as canvas)
- **Status:** Resolved — first-class TalkDSL `DrawingView` (Live host; `CanvasView` alias).

## Implemented Smalltalk

```smalltalk
DrawingView new
    drawingKey: 'drawingViewMain';
    width: (model at: #canvasWidth);
    height: (model at: #canvasHeight);
    lineColor: 'Green';
    lineWidth: 5;
    multiLine: (model at: #multiLineMode);
    clearOnFinish: (model at: #clearOnFinish);
    clearEpoch: (model at: #canvasEpoch);
    seedNonce: (model at: #seedNonce);
    backgroundBrushStart: 'Blue';
    backgroundBrushEnd: 'Yellow';
    onLineStarted: [ dispatch value: #drawingLineStarted ];
    onLineCompleted: [ :n | dispatch value: #{ #type -> #drawingLineCompleted. #value -> n } ];
    onLineCancelled: [ dispatch value: #drawingLineCancelled ];
    onPoint: [ :x :y | dispatch value: #{ #type -> #pointDrawn. #x -> x. #y -> y } ];
    yourself.
```

Clear all lines bumps `#canvasEpoch`. Add new line bumps `#seedNonce` (host appends a seeded stroke).

## Host / emitter notes

- Live + desktop Avalonia hosts cache the canvas by `drawingKey:` so MVU rebuilds do not wipe in-progress ink.
- Cached Border must be detached from its old visual parent before re-inserting (otherwise Avalonia throws “already has a visual parent”).
- Do not dispatch `onLineStarted:` / `onPoint:` mid-stroke — rebuild would drop pointer capture; log on `onLineCompleted:`.
- Pair with `DrawingPreview new drawingKey: …` (MAUI GestureImage). Bump `previewNonce:` / `previewMode: #snapshot|#random` for Display current / Generate Image.
- Fresh migrate emits `DrawingView new` with `lineColor:` / size from XAML (`EmitDrawingView`).
- Prefer `DrawingView` over Card `"Drawing"` stubs.
