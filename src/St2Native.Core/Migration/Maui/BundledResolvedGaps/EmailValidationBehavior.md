# Migration gap — EmailValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `EmailValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_EmailValidationBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `EmailValidationBehavior_*` share subject.

## Implemented Smalltalk

Validate on `TextField` `onChange:` — MAUI regex via `String>>isValidEmail` after `trimmed` (`DecorationsFlags.Trim`). Tint Valid (green) / Invalid (red); hide `Invalid Email` when valid.

```smalltalk
"In init — EmailValidationBehaviorPageApp"
#emailText -> ''.
#isValid -> false.

EmailValidationBehaviorPageApp >> applyEmailValidation: model [
    | text valid next |
    text := ((model at: #emailText) asString) trimmed.
    valid := text isValidEmail.
    next := model at: #isValid putImmutable: valid.
    ^ next at: #status putImmutable: (valid ifTrue: [ 'Valid email' ] ifFalse: [ 'Invalid Email' ])
]

"In update:model:"
#behavior_EmailValidationBehavior -> [
    | next |
    (((msg at: #value) asString) = ((model at: #emailText) asString)) ifTrue: [ ^ model ].
    next := model at: #emailText putImmutable: (msg at: #value) asString.
    self applyEmailValidation: next
].

"In view:dispatch:"
add: (TextField new
    text: (model at: #emailText) asString;
    placeholder: 'Email';
    foregroundColor: tint;
    onChange: [ :val | dispatch value: #{ #type -> #behavior_EmailValidationBehavior. #value -> val } ];
    yourself);
```

## Host / emitter notes

- Prefer MVU tint + `#isValid` over Platforms/*.st.
- Interpreter `String>>isValidEmail` matches CommunityToolkit primary email regex (`^[^@\s]+@[^@\s]+\.[^@\s]+$`, IgnoreCase).
