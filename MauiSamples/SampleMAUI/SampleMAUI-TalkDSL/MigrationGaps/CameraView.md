# Migration gap — CameraView

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/CameraView/CameraViewPage.xaml:17`
- **Message:** MAUI control `<CameraView>` → TalkDSL `CameraView` with Live Mac AVFoundation preview.
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`CameraViewPageApp`) via first-class `CameraView` + `#isPreviewing` / `#captureSeq`. Live host: FlashCap / FaceTime.

## Implemented Smalltalk

Drive `#isPreviewing` and increment `#captureSeq` for snapshots. Host paints the preview.

```smalltalk
add: (CameraView new
    isPreviewing: ((model at: #isPreviewing) == true);
    cameraName: (model at: #cameraNameText);
    captureSeq: (model at: #captureSeq);
    height: 280;
    yourself).
```

## Host / emitter notes

- Grant macOS Camera permission for the Live host process on first Start.
- Captures land as `/tmp/talkdsl-capture-N.jpg`.
