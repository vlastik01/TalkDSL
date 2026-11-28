# Migration gap — DatePicker

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Converters/DateTimeOffsetConverterPage.xaml:24`
- **Message:** MAUI control <DatePicker> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/DatePicker.md`; apply in Shared `CommunityToolkitMauiSample.st` — `DateTimeOffsetConverterPageApp` (`#setSelectedDate`)). Sibling `DatePicker_*` gaps share subject.

## Implemented Smalltalk

`DatePicker` → `TextField` holding ISO/date string + bound `#selectedDate` (or `#theDate` for `DateTimeOffset` demos).

```smalltalk
"In init"
#selectedDate -> '2024-01-01'.

"In update:model:"
#setSelectedDate -> [
    model at: #selectedDate putImmutable: (msg at: #value) asString
].

"In view:dispatch: — DateTimeOffsetConverterPageApp"
add: (TextField new
    text: (model at: #selectedDate) asString;
    placeholder: 'YYYY-MM-DD';
    onChange: [ :val | dispatch value: #{ #type -> #setSelectedDate. #value -> val } ];
    yourself);
add: (Label new text: (model at: #theDate) asString; yourself);
```

## Host / emitter notes

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/DatePicker.md` when remigrating other projects.
