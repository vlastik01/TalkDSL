# Migration gap — IsNullConverter

- **Category:** `Other`
- **Source:** `IsNullConverterPage` grid of default-value null checks
- **Message:** Labels mirrored raw values instead of True/False from nullability.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#intCheck -> 0.
#listCheck -> nil.
#stringCheck -> nil.
#objectCheck -> nil.

add: (Label new text: ((model at: #intCheck) isNil) asString; yourself).
add: (Label new text: ((model at: #listCheck) isNil) asString; yourself).
```

## Host / emitter notes

- Interpreter: `isNil` / `notNil`.
- Emitter maps `IsNullConverter` Text bindings to `((model at: #key) isNil) asString`.
- Nullable CLR types without initializers default to `nil` in MVU init.
