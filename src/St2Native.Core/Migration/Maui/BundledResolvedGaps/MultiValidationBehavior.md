# Migration gap — MultiValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `MultiValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_MultiValidationBehavior`.
- **Status:** Resolved — Live MVU mirrors number (−10…5) + password character rules.

## Implemented Smalltalk

```smalltalk
err := self numberError: text.  "NaN | Min: -10 | Max: 5 | ''"
digitOk := (text countCharacterType: 'Digit') >= 1.
"…"
TextField new isPassword: true; yourself.
Label shows 'True : at least 1 digit' / 'False : …' (not MAUI '{}{0}' literal).
```

## Host / emitter notes

- `String>>tryParseFloat` → nil when NaN.
- `TextField isPassword:` → Avalonia `PasswordChar`.
- Tint Valid green / Invalid red like MAUI ValidStyle / InvalidStyle.
