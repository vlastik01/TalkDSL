# Migration gap — DateTimeOffsetConverter

- **Category:** `Other`
- **Source:** `DateTimeOffsetConverterPage` DatePicker + Label bound to `DateTimeOffset`
- **Message:** DateTimeOffsetConverter + DatePicker not lowered.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#setTheDate -> [
    model at: #theDate putImmutable: (msg at: #value) asString
].
```

## Host / emitter notes

- See `DatePicker.md` for calendar host + `asDateTimeOffsetDisplay`.
- Emitter maps `Date="{Binding TheDate, Converter={StaticResource DateTimeOffsetConverter}}"` to `DatePicker value:/onChange:` and Labels on `#theDate` to `asDateTimeOffsetDisplay`.
