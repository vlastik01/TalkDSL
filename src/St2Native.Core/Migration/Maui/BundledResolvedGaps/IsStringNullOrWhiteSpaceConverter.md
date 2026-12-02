# Migration gap — IsStringNullOrWhiteSpaceConverter

- **Category:** `Other`
- **Source:** `IsStringNullOrWhiteSpaceConverterPage` Entry + Label
- **Message:** Label mirrored raw text instead of True/False from IsNullOrWhiteSpace.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#setLabelText -> [
    model at: #labelText putImmutable: (msg at: #value) asString
].

add: (Label new text: (((model at: #labelText) asString) isNullOrWhiteSpace) asString; yourself).
```

## Host / emitter notes

- Interpreter: `isNullOrWhiteSpace` / `notNullOrWhiteSpace`.
- Emitter maps `IsStringNullOrWhiteSpaceConverter` Text bindings.
