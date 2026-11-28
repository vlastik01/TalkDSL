# Migration gap — DatePicker

- **Category:** `Other`
- **Source:** MAUI `DatePicker` on converter / binding pages
- **Message:** No first-class `DatePicker` widget in MVP; placeholder Label emitted.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `DatePicker_*` share subject.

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

- Optional later: first-class `DatePicker` host; until then compose with `TextField`.
- Keep `DateTimeOffset` display as `Label` bound from converter logic in `update:model:`.