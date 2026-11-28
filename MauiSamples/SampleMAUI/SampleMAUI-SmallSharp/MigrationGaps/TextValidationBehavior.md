# Migration gap — TextValidationBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/TextValidationBehaviorPage.xaml:33`
- **Message:** Custom Behavior 'TextValidationBehavior' on <Entry> was hoisted to ViewModel stub #behavior_TextValidationBehavior.
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/TextValidationBehavior.md`; apply in Shared `CommunityToolkitMauiSample.st` — `TextValidationBehaviorPageApp` (`#behavior_TextValidationBehavior`)). Sibling `TextValidationBehavior_*` gaps share subject.

## Implemented Smalltalk

Digits-only validation on `onChange:` (parity with “Only numbers allowed” sample).

```smalltalk
"In init — TextValidationBehaviorPageApp"
#inputText -> ''.
#isValid -> true.

TextValidationBehaviorPageApp >> applyTextValidation: model [
    | text valid tint |
    text := (model at: #inputText) asString.
    valid := text isEmpty ifTrue: [ true ] ifFalse: [ text isAllDigits ].
    tint := valid ifTrue: [ '#000000' ] ifFalse: [ '#CD5C5C' ].
    ^ model at: #isValid putImmutable: valid.
]

"In update:model:"
#behavior_TextValidationBehavior -> [
    | next |
    next := model at: #inputText putImmutable: (msg at: #value) asString.
    self applyTextValidation: next
].

"In view:dispatch:"
add: (TextField new
    placeholder: 'Only numbers allowed';
    foregroundColor: tint;
    onChange: [ :val | dispatch value: #{ #type -> #behavior_TextValidationBehavior. #value -> val } ];
    yourself);
```

## Host / emitter notes

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/TextValidationBehavior.md` when remigrating other projects.
