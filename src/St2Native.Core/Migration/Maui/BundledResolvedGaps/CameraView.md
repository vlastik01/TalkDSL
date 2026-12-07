# Migration gap — CameraView

- **Category:** `Other`
- **Source:** MAUI CommunityToolkit `CameraView`
- **Message:** First-class TalkDSL `CameraView`; Live Mac host uses FlashCap / AVFoundation (FaceTime).
- **Status:** Resolved (bundled TalkDSL catalog + Live host).

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #isPreviewing -> false.
    #captureSeq -> 0.
    #cameraNameText -> 'Mac camera'.
    #status -> ''
}.

"In update:model:"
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
#captureImage -> [
    | next seq |
    ((model at: #isPreviewing) == true) ifFalse: [
        ^ model at: #status putImmutable: 'Start preview before capture'
    ].
    seq := ((model at: #captureSeq) asNumber asInteger) + 1.
    next := model at: #captureSeq putImmutable: seq.
    next at: #status putImmutable: ('Capture #' , seq asString)
].

"In view:dispatch:"
add: (CameraView new
    isPreviewing: ((model at: #isPreviewing) == true);
    cameraName: (model at: #cameraNameText);
    captureSeq: (model at: #captureSeq);
    height: 280;
    yourself).
```

## Host / emitter notes

- Live Avalonia: `LiveCameraPreviewHost` + FlashCap enumerates AVFoundation devices (FaceTime HD Camera).
- `isPreviewing: true` starts capture; `false` stops. Increment `captureSeq:` to save a JPEG under `/tmp`.
- macOS must allow Camera for the host process (Cursor / Terminal / TalkDSL). A system permission prompt appears on first Start.
- Remigrate emits `CameraView new isPreviewing: …`.
