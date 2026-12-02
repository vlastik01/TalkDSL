# Migration gap — NullableBoolComponentWithLabel

- **Category:** `Other`
- **Source:** Converter sample custom `NullableBoolComponentWithLabel`
- **Message:** No direct widget; was a Switch stub.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `NullableBoolComponentWithLabel_*` share subject.

## Implemented Smalltalk

MAUI is a Label whose `IsVisible` tracks a nullable bool from an IsString* converter.

```smalltalk
add: (Label new
    text: 'The converter''s result can also be bound to a nullable bool (bool?). This label shows only while the result is true.';
    visible: (((model at: #labelText) asString) notNullOrEmpty);
    color: '#888888';
    yourself).
```

## Host / emitter notes

- Emitter composes `NullableBoolComponentWithLabel` as Label + `visible:` from `NullableIsVisible` binding.
- Host: `visible:` collapses layout when false.
