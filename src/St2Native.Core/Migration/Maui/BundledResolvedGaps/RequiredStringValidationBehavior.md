# Migration gap — RequiredStringValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `RequiredStringValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_RequiredStringValidationBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `RequiredStringValidationBehavior_*` share subject.

## Implemented Smalltalk

Exact match `123` and required substring `123`.

```smalltalk
"In init:"
^ #{
    #exactText -> ''.
    #substringText -> ''.
    #exactValid -> false.
    #substringValid -> false.
    #status -> ''
}.

"In update:model:"
#behavior_RequiredStringValidationBehavior -> [
    | next text |
    text := (msg at: #value) ifNil: [ '' ] ifNotNil: [ (msg at: #value) asString ].
    next := model at: #exactText putImmutable: text.
    next := next at: #exactValid putImmutable: (text == '123').
    next at: #status putImmutable: ((text == '123') ifTrue: [ 'Exact match' ] ifFalse: [ 'Exact mismatch' ])
].
#setSubstringText -> [
    | next text ok |
    text := (msg at: #value) asString.
    ok := text includesSubstring: '123'.
    next := model at: #substringText putImmutable: text.
    next := next at: #substringValid putImmutable: ok.
    next at: #status putImmutable: (ok ifTrue: [ 'Substring OK' ] ifFalse: [ 'Substring missing 123' ])
].
```

## Host / emitter notes

- `onChange:` dispatches behavior message; tint fields green/red from `#exactValid` / `#substringValid`.