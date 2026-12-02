# Migration gap — TextCaseConverter

- **Category:** `Other`
- **Source:** `TextCaseConverterPage` Label Text + `TextCaseConverter` Type=Upper
- **Message:** Label mirrored raw input instead of uppercased string.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
add: (Label new
    text: ((model at: #input) asString) asUppercase;
    yourself).
```

## Host / emitter notes

- Interpreter: `asUppercase` (shared with MultiConverter).
- Emitter maps `TextCaseConverter` Text bindings to `asUppercase`.
