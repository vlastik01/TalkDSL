# Migration gap — IsStringNotNullOrEmptyConverter

- **Category:** `Other`
- **Source:** `IsStringNotNullOrEmptyConverterPage` Entry + Label + NullableBoolComponentWithLabel
- **Message:** Label mirrored raw text; nullable caption was a inert Switch stub.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#setLabelText -> [
    model at: #labelText putImmutable: (msg at: #value) asString
].

add: (Label new
    text: 'The converter''s result can also be bound to a nullable bool (bool?). This label shows only while the result is true.';
    visible: (((model at: #labelText) asString) notNullOrEmpty);
    yourself).
add: (Label new text: (((model at: #labelText) asString) notNullOrEmpty) asString; yourself).
```

## Host / emitter notes

- Interpreter: `notNullOrEmpty` / `isNullOrEmpty`.
- Emitter maps converter Text bindings; `NullableBoolComponentWithLabel` → Label + `visible:`.
