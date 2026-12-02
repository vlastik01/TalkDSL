# Migration gap — IsNotNullConverter

- **Category:** `Other`
- **Source:** `IsNotNullConverterPage` grid of default-value null checks
- **Message:** Labels mirrored raw values instead of True/False from nullability.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#intCheck -> 0.
#listCheck -> nil.
#stringCheck -> nil.
#objectCheck -> nil.

add: (Label new text: ((model at: #intCheck) notNil) asString; yourself).
add: (Label new text: ((model at: #listCheck) notNil) asString; yourself).
```

## Host / emitter notes

- Interpreter: `isNil` / `notNil` (nil early-return).
- Emitter maps `IsNotNullConverter` Text bindings to `((model at: #key) notNil) asString`.
- Nullable CLR types without initializers default to `nil` in MVU init.
