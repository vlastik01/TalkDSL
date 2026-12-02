# Migration gap — IsEqualConverter

- **Category:** `Other`
- **Source:** `IsEqualConverterPage` Entry + Label DataTrigger with `IsEqualConverter`
- **Message:** Hollow `inputValueTrigger` match; equality never evaluated.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
| equal |
equal := ((model at: #inputValue) asString) isEqualTo: 'MAUI'.
add: (Label new
    text: (equal ifTrue: [ 'Yes, it does!' ] ifFalse: [ 'No, it doesn''t' ]);
    fontSize: 24;
    color: (equal ifTrue: [ '#008000' ] ifFalse: [ '#FF0000' ]);
    yourself).
```

## Host / emitter notes

- Interpreter: `isEqualTo:`.
- Emitter: Label DataTrigger + `IsEqualConverter` → `ifTrue:ifFalse:` label pair (parameter from StaticResource key, e.g. MAUI).
