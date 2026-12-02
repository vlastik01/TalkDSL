# Migration gap — MultiConverter

- **Category:** `Other`
- **Source:** `MultiConverterPage` TextCase Upper + IsNotEqual MAUI chain; disabled MultiBinding button
- **Message:** Labels mirrored raw text; button stayed enabled.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#setEnteredName -> [
    model at: #enteredName putImmutable: (msg at: #value) asString
].

add: (Label new text: ((model at: #enteredName) asString) asUppercase; yourself).
add: (Label new text: (((((model at: #enteredName) asString) asUppercase) isEqualTo: 'MAUI') not) asString; yourself).
add: (Button new enabled: false; yourself).
```

## Host / emitter notes

- Interpreter: `asUppercase` / `asLowercase`.
- Emitter maps MyUpperCaseConverter / MyMultiConverter Text bindings.
- Sample MultiBinding disables the button → `enabled: false`.
