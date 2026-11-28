# Migration gap — CameraView

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/CameraView/CameraViewPage.xaml:17`
- **Message:** MAUI control <CameraView> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`CameraViewPageApp`) via declarative `Card` preview chrome + `#isPreviewing` / zoom / torch in `update:model:` (no Platforms/*.st). Emitter composes the same Card on remigrate.

## Implemented Smalltalk

MAUI `CameraView` (flash / torch / zoom / selected camera) → dark `Card` stand-in showing camera name, preview on/off, and zoom. Native capture/preview deferred.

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

"In view:dispatch: (replaces placeholder Label)"
add: (Card new
    backgroundColor: '#1C1C1E';
    cornerRadius: 12;
    padding: 16;
    height: 220;
    add: (VerticalStack new
        spacing: 8;
        add: (Label new text: 'Camera'; alignment: #center; fontSize: 18; bold; color: '#FFFFFF'; yourself);
        add: (Label new text: (model at: #cameraNameText) asString; alignment: #center; fontSize: 12; color: '#B0BEC5'; yourself);
        add: (Label new text: (((model at: #isPreviewing) == true) ifTrue: [ 'Preview on' ] ifFalse: [ 'Preview off' ]); alignment: #center; fontSize: 14; color: '#90CAF9'; yourself);
        add: (Label new text: ('Zoom: ' , (model at: #currentZoom) asString); alignment: #center; fontSize: 12; color: '#B0BEC5'; yourself);
        yourself);
    yourself);
```

## Host / emitter notes

- Prefer `Card` + Labels over a custom CameraView host or Platforms/*.st.
- Optional later: camera preview via `smallsharp.interop.json` / platform extensions; keep MVU state for torch/zoom/preview.
- Sibling controls on this page (Picker, Slider, FlexLayout) remain separate gaps.

## Platforms / interop

None for this sample. Do not add Platforms/*.st for preview chrome.
