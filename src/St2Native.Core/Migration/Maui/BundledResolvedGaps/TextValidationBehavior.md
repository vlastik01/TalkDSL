# Migration gap — TextValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `TextValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_TextValidationBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `TextValidationBehavior_*` share subject.

## Implemented Smalltalk

Digits-only validation on `onChange:` (parity with “Only numbers allowed” sample).

```smalltalk
"In init — TextValidationBehaviorPageApp"
#inputText -> ''.
#isValid -> true.

TextValidationBehaviorPageApp >> applyTextValidation: model [
    | text valid tint |
    text := (model at: #inputText) asString.
    valid := text isEmpty ifTrue: [ true ] ifFalse: [ text isAllDigits ].
    tint := valid ifTrue: [ '#000000' ] ifFalse: [ '#CD5C5C' ].
    ^ model at: #isValid putImmutable: valid.
]

"In update:model:"
#behavior_TextValidationBehavior -> [
    | next |
    next := model at: #inputText putImmutable: (msg at: #value) asString.
    self applyTextValidation: next
].

"In view:dispatch:"
add: (TextField new
    placeholder: 'Only numbers allowed';
    foregroundColor: tint;
    onChange: [ :val | dispatch value: #{ #type -> #behavior_TextValidationBehavior. #value -> val } ];
    yourself);
```

## Host / emitter notes

- Extend with regex `#pattern` when ValidationBehavior flags are migrated.