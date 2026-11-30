# Migration gap — NumericValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `NumericValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_NumericValidationBehavior`.
- **Status:** Resolved — Live MVU mirrors SafeEntry (1…100, ≤2 decimals) + IntervalEntry (0…100, multiples of 5).

## Implemented Smalltalk

```smalltalk
valid := self isValidNumber: text min: 1.0 max: 100.0 maxDecimals: 2 interval: nil.
valid := self isValidNumber: text min: 0.0 max: 100.0 maxDecimals: -1 interval: 5.0.
"Set Entry Value To Null → #numberText '' (invalid)."
```

Tint Valid green / Invalid red. Helpers: `tryParseFloat`, `decimalPlaceCount`, `isMultipleOf:`.

## Host / emitter notes

- Prefer declarative MVU over Platforms/*.st.
