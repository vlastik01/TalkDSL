# Migration gap — IsNotEqualConverter

- **Category:** `Other`
- **Source:** `IsNotEqualConverterPage` Entry + Label DataTrigger with `IsNotEqualConverter`
- **Message:** Hollow `inputValueTrigger` match; inequality never evaluated.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
| equal |
equal := ((model at: #inputValue) asString) isEqualTo: 'MAUI'.
add: (Label new
    text: (equal ifTrue: [ 'No, it does not' ] ifFalse: [ 'Yes, it does!' ]);
    fontSize: 24;
    color: (equal ifTrue: [ '#FF0000' ] ifFalse: [ '#008000' ]);
    yourself).
```

## Host / emitter notes

- Interpreter: `isEqualTo:` (shared with IsEqualConverter).
- Hoister stamps `IsEqualNegated` for `IsNotEqualConverter`; emitter uses equal→base / not-equal→Triggered setters.
