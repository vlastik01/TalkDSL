# Migration gap — IncMaxLength

- **Category:** `Other`
- **Source:** `MaxLengthReachedBehaviorPage` max-length stepper
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#incMaxLength -> [
    | next n |
    n := ((model at: #maxLength) asNumber asInteger) + 1.
    (n > 40) ifTrue: [ n := 40 ].
    next := model at: #maxLength putImmutable: n.
    next at: #status putImmutable: ('MaxLength ' , n asString)
].

#decMaxLength -> [
    | next n |
    n := ((model at: #maxLength) asNumber asInteger) - 1.
    (n < 1) ifTrue: [ n := 1 ].
    next := model at: #maxLength putImmutable: n.
    next at: #status putImmutable: ('MaxLength ' , n asString)
].

#setValue -> [
    | next text max |
    text := (msg at: #value) asString.
    max := (model at: #maxLength) asNumber asInteger.
    next := model at: #value putImmutable: text.
    (text size >= max) ifTrue: [
        next := next at: #commandExecutionText putImmutable: (('MaxLength reached with value: ' , text , '. ') , (model at: #commandExecutionText) asString).
        ^ next at: #status putImmutable: 'MaxLengthReached'
    ].
    next at: #status putImmutable: ('Length ' , (text size) asString)
].
```
