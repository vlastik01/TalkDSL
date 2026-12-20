# Migration gap — ActivityIndicator

- **Category:** `Other`
- **Source:** MAUI `ActivityIndicator`
- **Message:** MAUI ActivityIndicator → TalkDSL `Spinner` (ActivityIndicator is a Spinner subclass).
- **Status:** Resolved (bundled TalkDSL catalog + `TalkDSLMvuEmitter` + Live/desktop/Swift/Kotlin hosts).

## Implemented Smalltalk

MAUI `ActivityIndicator` (`IsRunning` / `IsVisible`) → `Spinner new isRunning: …; foregroundColor: …`.

`ActivityIndicator` remains a catalog subclass of `Spinner` for MAUI naming; migrate and Shared demos use `Spinner`.

ControlGallery pattern: Switch `runningSwitch` drives `#isRunning`.

```smalltalk
"In init"
#isRunning -> true.

"In update:model:"
#setIsRunning -> [
    model at: #isRunning putImmutable: ((msg at: #value) == true)
].

"In view:dispatch:"
add: (Spinner new
    isRunning: (model at: #isRunning);
    foregroundColor: '{AppThemeBinding Light=#512BD4, Dark=#A893FF}';
    yourself);
add: (Switch new
    isOn: (model at: #isRunning);
    onChange: [ :val | dispatch value: #{ #type -> #setIsRunning. #value -> val } ];
    yourself);
```

VM binding (`IsRunning="{Binding IsDownloadingImage}"`) emits `isRunning: (model at: #isDownloadingImage)`.

## Host / emitter notes

- Live / desktop: rotating stroke ellipse when `isRunning:` (`Spinner` or `ActivityIndicator` kind).
- Swift: `ProgressView` circular style.
- Kotlin: `CircularProgressIndicator`.
- Do not compose as Label + opacity; do not use Platforms/*.st for busy chrome.
