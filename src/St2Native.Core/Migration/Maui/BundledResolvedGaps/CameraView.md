# Migration gap — CameraView

- **Category:** `Other`
- **Source:** MAUI CommunityToolkit `CameraView`
- **Message:** No first-class camera preview widget in MVP; was a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog + `SmallSharpMvuEmitter` Card composition).

## Implemented Smalltalk

MAUI `CameraView` → dark `Card` preview chrome with camera/zoom/preview Labels. Drive `#isPreviewing` and zoom in `update:model:`.

```smalltalk
"In update:model:"
#todoGap -> [ model ].
#startCameraPreview -> [
    | next |
    next := model at: #isPreviewing putImmutable: true.
    next at: #status putImmutable: 'Preview started'
].
#stopCameraPreview -> [
    | next |
    next := model at: #isPreviewing putImmutable: false.
    next at: #status putImmutable: 'Preview stopped'
].
#zoomIn -> [
    | next z |
    z := (model at: #currentZoom) + 0.1.
    next := model at: #currentZoom putImmutable: z.
    next at: #currentZoomText putImmutable: ('Zoom: ' , z asString)
].
#zoomOut -> [
    | next z |
    z := (model at: #currentZoom) - 0.1.
    (z < 1) ifTrue: [ z := 1 ].
    next := model at: #currentZoom putImmutable: z.
    next at: #currentZoomText putImmutable: ('Zoom: ' , z asString)
].

"In view:dispatch:"
add: (Card new
    backgroundColor: '#1C1C1E';
    cornerRadius: 12;
    padding: 16;
    height: 220;
    add: (VerticalStack new
        spacing: 8;
        add: (Label new text: 'Camera'; alignment: #center; fontSize: 18; bold; color: '#FFFFFF'; yourself);
        add: (Label new text: (((model at: #isPreviewing) == true) ifTrue: [ 'Preview on' ] ifFalse: [ 'Preview off' ]); alignment: #center; fontSize: 14; color: '#90CAF9'; yourself);
        add: (Label new text: ('Zoom: ' , (model at: #currentZoom) asString); alignment: #center; fontSize: 12; color: '#B0BEC5'; yourself);
        yourself);
    yourself);
```

## Host / emitter notes

- Prefer declarative `Card` chrome over native camera handlers.
- Optional later: platform camera interop; keep torch/zoom/preview in MVU.
