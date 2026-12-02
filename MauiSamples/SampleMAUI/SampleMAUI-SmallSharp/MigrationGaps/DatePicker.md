# Migration gap — DatePicker

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Converters/DateTimeOffsetConverterPage.xaml:24`
- **Message:** MAUI control <DatePicker> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/DatePicker.md`; apply in Shared `DateTimeOffsetConverterPageApp`). Sibling `DatePicker_*` gaps share subject.

## Implemented Smalltalk

```smalltalk
"In init"
#theDate -> ('' todayDateString).

"In update:model:"
#setTheDate -> [
    model at: #theDate putImmutable: (msg at: #value) asString
].

"In view:dispatch:"
add: (DatePicker new
    value: (model at: #theDate) asString;
    onChange: [ :val | dispatch value: #{ #type -> #setTheDate. #value -> val } ];
    yourself);
add: (Label new text: ((model at: #theDate) asString asDateTimeOffsetDisplay); yourself);
```

## Host / emitter notes

Live composed date field + `Calendar` popup (not `CalendarDatePicker`); `asDateTimeOffsetDisplay` for DateTimeOffset Label.
