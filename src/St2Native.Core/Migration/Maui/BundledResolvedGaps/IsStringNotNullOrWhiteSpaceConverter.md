# Migration gap — IsStringNotNullOrWhiteSpaceConverter

- **Category:** `Other`
- **Source:** `IsStringNotNullOrWhiteSpaceConverterPage` Entry + Label
- **Message:** Label mirrored raw text instead of True/False from IsNullOrWhiteSpace negation.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#setLabelText -> [
    model at: #labelText putImmutable: (msg at: #value) asString
].

add: (Label new text: (((model at: #labelText) asString) notNullOrWhiteSpace) asString; yourself).
```

## Host / emitter notes

- Interpreter: `notNullOrWhiteSpace` / `isNullOrWhiteSpace`.
- Emitter maps `IsStringNotNullOrWhiteSpaceConverter` Text bindings.
