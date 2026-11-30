# Migration gap — RequiredStringValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `RequiredStringValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_RequiredStringValidationBehavior`.
- **Status:** Resolved — exact `123` + substring `123` with green/red tint.

## Implemented Smalltalk

```smalltalk
ok := text = '123'.                    "ExactMatch=true"
ok := text includesSubstring: '123'.  "ExactMatch=false"
```

## Host / emitter notes

- `String>>includesSubstring:` uses current-culture `Contains` (MAUI parity).
- Tint Valid `#008000` / Invalid `#CD5C5C`.
