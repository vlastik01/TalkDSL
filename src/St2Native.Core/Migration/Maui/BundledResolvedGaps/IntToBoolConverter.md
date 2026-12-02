# Migration gap — IntToBoolConverter

- **Category:** `Other`
- **Source:** `IntToBoolConverterPage` Entry + Label with `IntToBoolConverter`
- **Message:** Label mirrored raw Number instead of True/False.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
add: (Label new
    text: (((model at: #number) asNumber) asIntToBool) asString;
    yourself).
```

## Host / emitter notes

- Interpreter: `asIntToBool` → `value != 0`.
- Emitter maps `Converter={StaticResource IntToBoolConverter}` Text bindings.
