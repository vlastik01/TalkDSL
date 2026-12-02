# Migration gap — DoubleToIntConverter

- **Category:** `Other`
- **Source:** `DoubleToIntConverterPage` Entry + Label with `DoubleToIntConverter`
- **Message:** Binding converters not lowered into Smalltalk; Label mirrored raw Input.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init"
#input -> ''.

"In update:model:"
#setInput -> [
    model at: #input putImmutable: (msg at: #value) asString
].

"In view:dispatch:"
add: (TextField new
    text: (model at: #input) asString;
    placeholder: 'Example 2.3';
    onChange: [ :val | dispatch value: #{ #type -> #setInput. #value -> val } ];
    yourself).
add: (Label new
    text: (((model at: #input) asNumber) doubleToIntRatio: 1) asString;
    padding: 7;
    yourself).
```

## Host / emitter notes

- Interpreter: `asNumber`, `doubleToIntRatio:` → `(int)Math.Round(value * ratio)` (CommunityToolkit `DoubleToIntConverter`).
- Emitter maps `Text="{Binding Input, Converter={StaticResource DoubleToIntConverter}, ConverterParameter=1}"` to `doubleToIntRatio:`.
- Ratio comes from `ConverterParameter` or converter `Ratio` (default 1).
