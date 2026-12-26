# Host parity gaps

Smalltalk says what the screen does. Each host does it on its own.
Live can implement a behavior while the SwiftUI and Compose emitters still skip it.
A device build then does not match the Live window.

`MigrationGaps/` is written only by `migrate-maui`. It lists MAUI that did not become Smalltalk.
This file is written by `st2native host-parity`. It lists Live behaviors the native emitters still lack.

Checks live in `HostParityReport.Checks`. Each check looks for a source marker:
`MainWindow.axaml.cs` (Live), `SwiftEmitter.cs` (iOS), `KotlinAndroidEmitter.cs` (Android).
A row closes when the missing emitter contains its marker. Run the command again to refresh this file.

```bash
dotnet run --project src/St2Native.Cli -- host-parity
```

Exit code 2 means at least one gap is open. Exit code 0 means every listed behavior is in all three hosts.

Gaps: 1

## FlyoutSlide

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## CardBackgroundBrush

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## NavigationPageSlide

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## BorderAsymmetricCornerRadius

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## EditorMultilineTop

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## ImageHeightOnlyAspect

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## SearchBarClearButton

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## SearchBarTextFieldInPlacePatch

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## TextFieldPropertyTrigger

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## TextFieldColorToFluentResources

- **Live:** present
- **Swift:** missing
- **Kotlin:** present
- **What to fix:** MAUI Trigger EnterActions/ExitActions (FadeTriggerAction) tween Entry BackgroundColor over 1s on IsFocused. Migrated as animateOnFocus:/animateOnBlur: (Anim backgroundColorTo:…). Live SetControlBackground tweens the TextBox fill through Fluent TextControlBackground* resources and cancels a running fade on the same field. Kotlin tweens the TextField container color with a Compose Animatable keyed on focus. Swift does not play animateOnFocus: yet.

## ActivityIndicatorIsRunning

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## CarouselIndicatorPosition

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## RefreshViewPointerPull

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## SwipeViewReveal

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## RaisedButtonPress

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## RaisedButtonNativePress

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## EllipseShape

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## GraphicsViewAnalogClock

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## LineShape

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## PolygonShape

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## PolylineShape

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## WebViewSource

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## WebViewLocalAssetWasm

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## TabBarSelectionSlide

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## AbsoluteLayoutPositionProportional

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## DatePickerNativeDialog

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## RadioButtonControl

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## StepperControl

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## TimePickerNativeDialog

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## PickerControl

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## Grid2DTracksAndSpans

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## ProgressBarControl

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## RadialGaugeChart

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## BarGaugeChart

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## ImageAspectFit

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## WrapStackLayout

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## LabelUnderline

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## WidgetEnabled

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## ButtonPressedChrome

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## SliderAccentTrack

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## PageFlowDirection

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## GridSpanAutoColumn

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## WidgetRotationScale

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## DockPanelSpacingZero

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## ScreenMetrics

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## LabelMaxWidth

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## ResponsiveStackOrientation

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## ResponsiveStackResizePatch

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## ResponsiveStackVerticalFill

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## VideoPlayback

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## VideoTransport

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## MediaPick

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## GridCellDescendants

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## CardAnimateOnTap

- **Live:** present
- **Swift:** present
- **Kotlin:** present

## GridStarRowInScroll

- **Live:** present
- **Swift:** present
- **Kotlin:** present

