# Migration gap — ActivityIndicator

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Converters/ByteArrayToImageSourceConverterPage.xaml:33`
- **Message:** MAUI control <ActivityIndicator> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`ByteArrayToImageSourceConverterPageApp`) via declarative composition (no custom Platforms/*.st).

## Implemented Smalltalk

`IsRunning` / `IsVisible` → model `#isDownloadingImage`. Busy chrome is a `Label` with `opacity:` 1/0 (same pattern the migrator uses for `IsVisible=False`).

```smalltalk
"In update:model:"
#todoGap -> [
    model at: #isDownloadingImage putImmutable: (
        ((model at: #isDownloadingImage) == true) ifTrue: [ false ] ifFalse: [ true ])
].
#downloadDotNetBotImage -> [
    ((model at: #isDownloadingImage) == true)
        ifTrue: [ model ]
        ifFalse: [
            (((model at: #dotNetBotImageByteArray) asString) == '')
                ifTrue: [
                    | next |
                    next := model.
                    next := next at: #isDownloadingImage putImmutable: true.
                    next := next at: #labelText putImmutable: 'Downloading image as a byte[]…'.
                    next withCmd: (Cmd delay: 1500 msg: #downloadDotNetBotImageFinished)
                ]
                ifFalse: [ model ]
        ]
].
#downloadDotNetBotImageFinished -> [
    | next |
    next := model.
    next := next at: #isDownloadingImage putImmutable: false.
    next := next at: #dotNetBotImageByteArray putImmutable: 'downloaded'.
    next := next at: #labelText putImmutable: 'The above image was downloaded as a byte[]'.
    next
].

"In view:dispatch: (replaces placeholder Label)"
add: (Label new
    text: 'Downloading…';
    alignment: #center;
    fontSize: 14;
    color: '#1976D2';
    opacity: (((model at: #isDownloadingImage) == true) ifTrue: [ 1 ] ifFalse: [ 0 ]);
    yourself);
```

## Host / emitter notes

- No new widget kind required for this sample: Live Desktop / Swift / Kotlin / C# emitters already honor `Label` + `opacity:`.
- Color `#1976D2` matches MAUI `NormalButtonBackgroundColor`.
- `#todoGap` toggles busy state for manual checks; production path is `#downloadDotNetBotImage` → `Cmd delay:` → `#downloadDotNetBotImageFinished`.
- Optional later: first-class `ActivityIndicator` / `Progress` widget mapped to Avalonia `ProgressBar` (indeterminate), SwiftUI `ProgressView`, Compose `CircularProgressIndicator`. Not needed for this page.

## Platforms / interop

None. Prefer keeping this declarative; do not add Platforms/*.st for a spinner.
