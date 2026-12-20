# Migration gap — DatePicker

- **Category:** `Other`
- **Source:** MAUI `DatePicker` on converter / binding pages
- **Message:** No first-class `DatePicker` widget in MVP; placeholder Label emitted.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `DatePicker_*` share subject.

## Implemented Smalltalk

MAUI `DatePicker` → TalkDSL `DatePicker` (`value:` / `onChange:` with `yyyy-MM-dd`).

```smalltalk
"In init"
#theDate -> ('' todayDateString).

"In update:model:"
#setTheDate -> [
    model at: #theDate putImmutable: (msg at: #value) asString
].

"In view:dispatch: — DateTimeOffsetConverterPageApp"
add: (DatePicker new
    value: (model at: #theDate) asString;
    alignment: #center;
    onChange: [ :val | dispatch value: #{ #type -> #setTheDate. #value -> val } ];
    yourself);
add: (Label new
    text: ((model at: #theDate) asString asDateTimeOffsetDisplay);
    alignment: #center;
    bold;
    yourself);
```

## Host / emitter notes

- Live + desktop: composed date field (`format:` default `M/d/yyyy`, supports `'D'` long date and custom patterns) + light-dismiss `Popup`/`Calendar` (not `CalendarDatePicker`, which collapses under StackPanel).
- Android (`KotlinAndroidEmitter.cs`): `TalkDSLDatePicker` backed by native `android.app.DatePickerDialog` (`value:`, `format:`, `onChange:`), with local fallback state when `onChange:` is omitted.
- iOS (`SwiftEmitter.cs`): `SsDatePickerView` backed by `SwiftUI.DatePicker`.
- Unbound `<DatePicker Format="D" />` wires `#selectedDate -> '' todayDateString`, `#setSelectedDate`, `format: 'D'`, and `onChange:` automatically.
- Interpreter: `todayDateString`, `asDateTimeOffsetDisplay` (en-US `DateTimeOffset` midnight UTC).
- `Date` binding with `DateTimeOffsetConverter` marks the model key for offset Label text.
- Host parity check: `DatePickerNativeDialog` in `HostParityReport.Checks` (`HostParityReportTests`).
