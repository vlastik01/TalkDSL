# Migration gap — MaxLengthReachedBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/MaxLengthReachedBehaviorPage.xaml:61`
- **Message:** Custom Behavior 'MaxLengthReachedBehavior' on <Entry> was hoisted to ViewModel stub #behavior_MaxLengthReachedBehavior.
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/MaxLengthReachedBehavior.md`; apply in Shared `CommunityToolkitMauiSample.st` — `MaxLengthReachedBehaviorPageApp` (`#setInputText`)). Sibling `MaxLengthReachedBehavior_*` gaps share subject.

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

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/MaxLengthReachedBehavior.md` when remigrating other projects.
