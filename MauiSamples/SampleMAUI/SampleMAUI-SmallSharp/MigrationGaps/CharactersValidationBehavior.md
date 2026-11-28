# Migration gap — CharactersValidationBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/CharactersValidationBehaviorPage.xaml:73`
- **Message:** Custom Behavior 'CharactersValidationBehavior' on <Entry> was hoisted to ViewModel stub #behavior_CharactersValidationBehavior.
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`CharactersValidationBehaviorPageApp`) via declarative MVU validation (`#inputText` size vs `#minCount`/`#maxCount`, Valid/Invalid tint). Sibling `_2` shares subject. No Platforms/*.st.

## Implemented Smalltalk

MAUI `CharactersValidationBehavior` (`ValidateOnValueChanged`, min/max CharacterType counts, Valid/Invalid styles) → `TextField` `onChange:` dispatching `#behavior_CharactersValidationBehavior` / `#setInputText`, then `applyCharactersValidation:` sets `#isValid` and `#visualStateEntryState`.

```smalltalk
"In update:model:"
#behavior_CharactersValidationBehavior -> [
    | next |
    next := ((msg at: #value) == nil)
        ifTrue: [ model ]
        ifFalse: [ model at: #inputText putImmutable: (msg at: #value) asString ].
    self applyCharactersValidation: next
].
#setInputText -> [
    | next |
    next := model at: #inputText putImmutable: (msg at: #value) asString.
    self applyCharactersValidation: next
].

"applyCharactersValidation: (MVP: CharacterType.Any → matching count = text size)"
count := text size.
valid := (count >= min) ifTrue: [ count <= max ] ifFalse: [ false ].

"In view:dispatch:"
onChange: [ :val | dispatch value: #{ #type -> #behavior_CharactersValidationBehavior. #value -> val } ];
foregroundColor: tint;  "green when valid, IndianRed when invalid"
```

## Host / emitter notes

- Prefer MVU count checks + `foregroundColor:` over IconTint / Platforms/*.st validators.
- MVP treats matching count as `text size` (Any). Per-flag Digit/Letter predicates can refine later without changing the message wire-up.
- Picker → `ListView` for `#characterTypes`.

## Platforms / interop

None. Do not add Platforms/*.st for this behavior.
