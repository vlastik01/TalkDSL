# Migration gap — Video

- **Category:** `Other`
- **Source:** MAUI CreateHandlerDemo `<controls:Video>` (custom handler over the platform player)
- **Message:** MAUI control <Video> does not have a direct built-in TalkDSL widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `Video_*` share subject.

## Implemented Smalltalk

```smalltalk
Video new
    source: 'https://archive.org/download/BigBuckBunny_328/BigBuckBunny_512kb.mp4';
    autoPlay: false;
    transportControls: false;
    isLooping: true;
    playState: (model at: #playState);
    seekTo: (model at: #seekTo);
    onStatusChanged: [ :s | dispatch value: #{ #type -> #videoStatus. #value -> s } ];
    onPositionChanged: [ :p | dispatch value: #{ #type -> #videoPosition. #value -> p } ];
    onDurationChanged: [ :d | dispatch value: #{ #type -> #videoDuration. #value -> d } ];
    yourself
```

Transport and position bar (`update:model:`; `videoTimes:position:duration:` writes `#positionSeconds`,
`#durationSeconds`, and the `hh:mm:ss` strings `#position` / `#timeToEnd`):

```smalltalk
#videoStatus -> [ model at: #status putImmutable: (msg at: #value) ].
#videoPosition -> [ self videoTimes: model position: (msg at: #value) duration: (model at: #durationSeconds) ].
#videoDuration -> [ self videoTimes: model position: (model at: #positionSeconds) duration: (msg at: #value) ].
#videoSeek -> [ (self videoTimes: model position: (msg at: #value) duration: (model at: #durationSeconds)) at: #seekTo putImmutable: (msg at: #value) ].
#playPauseButtonClicked -> [
    ((model at: #status) == #playing)
        ifTrue: [ model at: #playState putImmutable: #pause ]
        ifFalse: [ ((model at: #status) == #paused)
            ifTrue: [ model at: #playState putImmutable: #play ]
            ifFalse: [ model ] ] ].
#stopButtonClicked -> [ model at: #playState putImmutable: #stop ].
#mediaPicked -> [ model at: #source putImmutable: (msg at: #value) ]
```

Seek bar and library button (`view:dispatch:`):

```smalltalk
Slider new
    min: 0;
    max: (((model at: #durationSeconds) <= 0) ifTrue: [ 1 ] ifFalse: [ model at: #durationSeconds ]);
    value: (model at: #positionSeconds);
    sliderKey: #videoPosition;
    onChange: [ :v | dispatch value: #{ #type -> #videoSeek. #value -> v } ];
    enabled: (((model at: #status) == #notReady) ifTrue: [ false ] ifFalse: [ true ]);
    yourself.
Button new
    text: 'Show Video Library';
    pickMedia: #video;
    onMediaPicked: [ :path | dispatch value: #{ #type -> #mediaPicked. #value -> path } ];
    yourself
```

## Host / emitter notes

- `Video` is a catalog widget. Props: `source:` (URL, absolute path, or a bundled asset name such as
  `'AppleVideo.mp4'`), `autoPlay:` (default true), `transportControls:` (MAUI
  `AreTransportControlsEnabled`, default true), `isLooping:`, `playState:` (`#play` / `#pause` / `#stop`
  for custom transport buttons).
- Migrate: `MauiVideoHoister` resolves `Source` from a URL attribute, `{StaticResource Key}` of a
  `UriVideoSource` / `FileVideoSource` / `ResourceVideoSource` in App.xaml, or a nested
  `<Video.Source><ResourceVideoSource>` whose Path is an `OnPlatform` (MacCatalyst / iOS value wins).
  `x:Array` rows with `VideoSource="{StaticResource Key}"` are seeded with the URL.
  `CopyMauiImageAssets` copies `Resources/Raw/*.mp4|m4v|mov` into `Assets/`.
- Hosts reuse the platform player (`HOST_PARITY: VideoPlayback`):
  Live macOS `AVPlayerView` (`LiveVideoControl` + `Native/LiveVideo`), iOS `AVPlayerViewController`,
  Android `VideoView` + `MediaController` (assets copied to `app/src/main/assets/`).
  The generated desktop app shows a black stand-in with the source.
- Live: an empty `source:` is a plain black frame, not a native view, so overlays such as
  "Choose a movie below" stay visible (a native NSView paints over Avalonia siblings).
- Transport (`HOST_PARITY: VideoTransport`): `MauiVideoHoister` classifies code-behind handlers that call
  `video.Play()` / `Pause()` / `Stop()` (toggle / play / pause / stop) and stamps the Video with the events its
  page binds (`Status`, `Position` / `Duration` / `TimeToEnd`). A Slider subclass bound to `Duration` +
  `Position` (MAUI `PositionSlider`) becomes the seek bar. DataTriggers on `{x:Static VideoStatus.Member}` lower
  to per-property `((model at: #status) == #member) ifTrue: […] ifFalse: […]` (last trigger wins), and
  `Value="{x:Null}"` lowers to `(model at: #key) asString isEmpty`.
- Hosts report status as `#notReady` / `#playing` / `#paused` and position / duration in whole seconds;
  `seekTo:` seeks when the value changes. Live keeps one `LiveVideoControl` per source across re-renders
  (Avalonia defers native teardown), and its Slider does not echo model-driven values as `onChange:`.
- Library (`HOST_PARITY: MediaPick`): a Clicked handler that awaits `MediaPicker.PickVideo(s)Async` and sets
  `video.Source = new FileVideoSource { … }` → `Button pickMedia: #video; onMediaPicked:`. Live opens the Avalonia
  storage picker, Android the Photo Picker (`content://` URI), iOS `UIImagePickerController`.
- Selection: `SelectionChanged` that sets `video.Source = (UriVideoSource)Application.Current.Resources[key]`
  seeds each `x:String` row with its resolved URL; `Video BindingContext="{x:Reference list}, Path=SelectedItem"`
  makes a row tap copy the row's `VideoSource` into the key the Video reads.
- iOS bundles `Assets/*.mp4|m4v|mov` as app resources (not `UIAppFonts`).
