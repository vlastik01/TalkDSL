# Migration gap — TextValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `TextValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_TextValidationBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `TextValidationBehavior_*` share subject.

## Implemented Smalltalk

Sample: `RegexPattern="^[0-9]*$"` + `DecorationsFlags=Trim` + ValidStyle Green / InvalidStyle Red + `ValidateOnValueChanged`.

```smalltalk
#behavior_TextValidationBehavior -> [
    | text next valid |
    text := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
    (((model at: #inputText) asString) = text) ifTrue: [ ^ model ].
    next := model at: #inputText putImmutable: text.
    valid := text trimmed matchesRegex: '^[0-9]*$'.
    next := next at: #isValid putImmutable: valid.
    next at: #status putImmutable: (valid ifTrue: [ '' ] ifFalse: [ 'Invalid' ])
].
```

View tint: Valid `#008000` / Invalid `#FF0000` from `#isValid`.

## Host / emitter notes

- Interpreter: `String>>matchesRegex:` / `trimmed` / `isAllDigits`.
- Prefer MVU `foregroundColor:` over Platforms/*.st.
