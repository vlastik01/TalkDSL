# Migration gap — MaxLengthReachedBehavior

- **Category:** `Behavior`
- **Source:** MAUI `MaxLengthReachedBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_MaxLengthReachedBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `MaxLengthReachedBehavior_*` share subject.

## Implemented Smalltalk

`TextField` `onChange:` compares `size` to `#maxLength`; fire `#maxLengthReached` once at threshold.

```smalltalk
"In init — MaxLengthReachedBehaviorPageApp"
#maxLength -> 10.
#inputText -> ''.
#status -> ''.

"In update:model:"
#setInputText -> [
    | next text len |
    text := (msg at: #value) asString.
    next := model at: #inputText putImmutable: text.
    len := text size.
    (len >= (model at: #maxLength))
        ifTrue: [
            (next at: #status putImmutable: ('MaxLength reached with value: ' , text))
                withCmd: (Cmd focusNext: #nextField)
        ]
        ifFalse: [ next ]
].

"In view:dispatch:"
add: (TextField new
    text: (model at: #inputText) asString;
    onChange: [ :val | dispatch value: #{ #type -> #setInputText. #value -> val } ];
    yourself);
```

## Host / emitter notes

- Prefer MVU length guard over native `MaxLengthReached` behavior host.