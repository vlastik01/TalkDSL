# Migration gap — RequiredStringValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `RequiredStringValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_RequiredStringValidationBehavior`.
- **Status:** Resolved — exact `123` + substring `123` with green/red tint.

## Implemented Smalltalk

Default remigrate fill uses substring match (`ExactMatch=false`). Exact-match siblings refine Shared further.

```smalltalk
#behavior_RequiredStringValidationBehavior -> [
    | text next ok |
    text := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
    next := model at: #requiredText putImmutable: text.
    ok := text includesSubstring: '123'.
    next := next at: #isValid putImmutable: ok.
    next at: #status putImmutable: (ok ifTrue: [ 'Valid' ] ifFalse: [ 'Invalid' ])
].
```

## Host / emitter notes

- `String>>includesSubstring:` uses current-culture `Contains` (MAUI parity).
- Tint Valid `#008000` / Invalid `#CD5C5C`.
