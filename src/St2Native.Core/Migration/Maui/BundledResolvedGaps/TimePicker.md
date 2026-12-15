# Migration gap — TimePicker

- **Category:** `Other`
- **Source:** MAUI `TimePicker` (`Time`, `Format`)
- **Message:** First-class `TimePicker` widget (`value:`, `format:`, `onChange:`) across Live, Desktop, SwiftUI, and Kotlin Compose.
- **Status:** Resolved (bundled TalkDSL catalog + `TalkDSLMvuEmitter` first-class `TimePicker`). Sibling `TimePicker_*` share subject.

## Implemented Smalltalk

MAUI `TimePicker` → TalkDSL `TimePicker` (`value:`, `format:`, `onChange:`):

```smalltalk
"In init"
#selectedTime -> '12:00:00 AM'.

"In update:model:"
#setSelectedTime -> [
    model at: #selectedTime putImmutable: ((msg at: #value) asString)
].

"In view:dispatch:"
add: (TimePicker new
    value: (model at: #selectedTime) asString;
    format: 'T';
    onChange: [ :val | dispatch value: #{ #type -> #setSelectedTime. #value -> val } ];
    yourself);
```

## Host / emitter notes

- Live + desktop: Avalonia `TimePicker` honoring `value:`, `format:`, `onChange:`.
- Android (`KotlinAndroidEmitter.cs`): `TalkDSLTimePicker` backed by native `android.app.TimePickerDialog`.
- iOS (`SwiftEmitter.cs`): `SsTimePickerView` backed by `SwiftUI.DatePicker(..., displayedComponents: [.hourAndMinute])`.
- Host parity check: `TimePickerNativeDialog` in `HostParityReport.Checks` (`HostParityReportTests`).
