# Migration gap — MultiValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `MultiValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_MultiValidationBehavior`.
- **Status:** Resolved — Live MVU mirrors number (−10…5) + password character rules.

## Implemented Smalltalk

Default remigrate fill checks at least one digit (password character rule). Number-range siblings refine Shared further.

```smalltalk
#behavior_MultiValidationBehavior -> [
    | text next digitOk |
    text := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
    next := model at: #passwordText putImmutable: text.
    digitOk := (text countCharacterType: 'Digit') >= 1.
    next := next at: #isValid putImmutable: digitOk.
    next at: #status putImmutable: (digitOk ifTrue: [ 'True : at least 1 digit' ] ifFalse: [ 'False : at least 1 digit' ])
].
```

## Host / emitter notes

- `String>>tryParseFloat` → nil when NaN.
- `TextField isPassword:` → Avalonia `PasswordChar`.
- Tint Valid green / Invalid red like MAUI ValidStyle / InvalidStyle.
