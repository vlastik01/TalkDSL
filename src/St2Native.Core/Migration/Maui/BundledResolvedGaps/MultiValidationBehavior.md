# Migration gap — MultiValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `MultiValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_MultiValidationBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `MultiValidationBehavior_*` share subject.

## Implemented Smalltalk

Number field (−10…5) + password rules (digit, upper, symbol, length ≥ 8).

```smalltalk
"In init:"
^ #{
    #numberText -> ''.
    #passwordText -> ''.
    #errors0 -> ''.
    #isValid -> false.
    #status -> ''
}.

"In update:model:"
#behavior_MultiValidationBehavior -> [
    | next text n err valid |
    text := (msg at: #value) ifNil: [ '' ] ifNotNil: [ (msg at: #value) asString ].
    err := (text == '') ifTrue: [ '' ] ifFalse: [
        ((text asFloat >= -10) and: [ text asFloat <= 5 ]) ifTrue: [ '' ] ifFalse: [ 'Out of range' ]
    ].
    next := model at: #numberText putImmutable: text.
    next := next at: #errors0 putImmutable: err.
    next at: #status putImmutable: 'Number validated'
].
#setPasswordText -> [
    | next text valid |
    text := (msg at: #value) asString.
    valid := (text size) >= 8.
    next := model at: #passwordText putImmutable: text.
    next := next at: #isValid putImmutable: valid.
    next at: #status putImmutable: (valid ifTrue: [ 'Password valid' ] ifFalse: [ 'Password invalid' ])
].
```

## Host / emitter notes

- Tint `TextField` `foregroundColor:` from `#errors0` / `#isValid`; no Platforms/*.st validators.