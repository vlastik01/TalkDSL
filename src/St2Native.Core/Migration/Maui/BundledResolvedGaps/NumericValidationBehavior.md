# Migration gap — NumericValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `NumericValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_NumericValidationBehavior`.
- **Status:** Resolved — Live MVU mirrors SafeEntry (1…100, ≤2 decimals) + IntervalEntry (0…100, multiples of 5).

## Implemented Smalltalk

Default remigrate fill mirrors SafeEntry (1…100, ≤2 decimals). Interval / null-clear pages refine Shared further.

```smalltalk
#behavior_NumericValidationBehavior -> [
    | text next n valid |
    text := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
    next := model at: #numberText putImmutable: text.
    n := text tryParseFloat.
    valid := (n == nil)
        ifTrue: [ false ]
        ifFalse: [ ((n >= 1.0) and: [ n <= 100.0 ]) and: [ (text decimalPlaceCount) <= 2 ] ].
    next := next at: #isValid putImmutable: valid.
    next at: #status putImmutable: (valid ifTrue: [ 'Valid' ] ifFalse: [ 'Invalid' ])
].
```

Tint Valid green / Invalid red. Helpers: `tryParseFloat`, `decimalPlaceCount`, `isMultipleOf:`.

## Host / emitter notes

- Prefer declarative MVU over Platforms/*.st.
