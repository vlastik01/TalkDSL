# Migration gap — EmailValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `EmailValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_EmailValidationBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `EmailValidationBehavior_*` share subject.

## Implemented Smalltalk

Validate on `TextField` `onChange:` — simple email heuristic (`@` + `.` after `@`).

```smalltalk
"In init — EmailValidationBehaviorPageApp"
#emailText -> ''.
#isValid -> false.

EmailValidationBehaviorPageApp >> applyEmailValidation: model [
    | text valid tint |
    text := (model at: #emailText) asString.
    valid := (text includesSubstring: '@')
        ifTrue: [ ((text indexOf: '@') < (text size)) and: [ text includesSubstring: '.' ] ]
        ifFalse: [ false ].
    tint := valid ifTrue: [ '#008000' ] ifFalse: [ '#CD5C5C' ].
    ^ model
        at: #isValid putImmutable: valid
        at: #status putImmutable: (valid ifTrue: [ 'Valid email' ] ifFalse: [ 'Invalid Email' ]).
]

"In update:model:"
#behavior_EmailValidationBehavior -> [
    | next |
    next := model at: #emailText putImmutable: (msg at: #value) asString.
    self applyEmailValidation: next
].

"In view:dispatch:"
add: (TextField new
    placeholder: 'Email';
    foregroundColor: tint;
    onChange: [ :val | dispatch value: #{ #type -> #behavior_EmailValidationBehavior. #value -> val } ];
    yourself);
```

## Host / emitter notes

- Prefer MVU tint + `#isValid` over Platforms/*.st.
- Regex can replace heuristic when interpreter supports it.