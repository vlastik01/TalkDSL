# Migration gap — NumericValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `NumericValidationBehavior` on `Entry`
- **Message:** Custom Behavior 'NumericValidationBehavior' on <Entry> was hoisted to ViewModel stub #behavior_NumericValidationBehavior.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Parses numeric text; sets `#isValid` (min 1, max 100).

```smalltalk
"In update:model:"
#behavior_NumericValidationBehavior -> [
    | text val valid next |
    text := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
    val := (text asNumber) ifNil: [ nil ].
    valid := (val == nil) ifFalse: [
        (val >= 1) ifTrue: [ val <= 100 ] ifFalse: [ false ]
    ] ifTrue: [ false ].
    next := model at: #inputText putImmutable: text.
    next := next at: #isValid putImmutable: valid.
    next at: #status putImmutable: (valid ifTrue: [ 'Valid number' ] ifFalse: [ 'Invalid number' ])
].
```

## Host / emitter notes

- Prefer declarative MVU in `NumericValidationBehaviorPageApp` over Platforms/*.st.
- Catalog symbol: `#behavior_NumericValidationBehavior` (also ` #todoGap` when subject matches).
