# Migration gap — EmailValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `EmailValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_EmailValidationBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `EmailValidationBehavior_*` share subject.

## Implemented Smalltalk

Validate on `TextField` `onChange:` — MAUI regex via `String>>isValidEmail` after `trimmed` (`DecorationsFlags.Trim`). Tint Valid (green) / Invalid (red); hide `Invalid Email` when valid.

```smalltalk
#behavior_EmailValidationBehavior -> [
    | text next valid |
    text := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
    (((model at: #emailText) asString) = text) ifTrue: [ ^ model ].
    next := model at: #emailText putImmutable: text.
    valid := text trimmed isValidEmail.
    next := next at: #isValid putImmutable: valid.
    next at: #status putImmutable: (valid ifTrue: [ 'Valid email' ] ifFalse: [ 'Invalid Email' ])
].
```

## Host / emitter notes

- Prefer MVU tint + `#isValid` over Platforms/*.st.
- Interpreter `String>>isValidEmail` matches CommunityToolkit primary email regex (`^[^@\s]+@[^@\s]+\.[^@\s]+$`, IgnoreCase).
- Wire view `onChange:` to `#behavior_EmailValidationBehavior` (or remigrate + hand-tune view).
