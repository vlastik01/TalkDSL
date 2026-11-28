# Migration gap — CharactersValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `CharactersValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_CharactersValidationBehavior`; no native validator in MVP.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `CharactersValidationBehavior_*` share subject.

## Implemented Smalltalk

Validate on value change: store `#inputText`, compare `size` to `#minCount`/`#maxCount` (Any semantics), set `#isValid` / `#visualStateEntryState`, tint `TextField` `foregroundColor:`.

```smalltalk
"In update:model:"
#behavior_CharactersValidationBehavior -> [
    | next |
    next := ((msg at: #value) == nil)
        ifTrue: [ model ]
        ifFalse: [ model at: #inputText putImmutable: (msg at: #value) asString ].
    self applyCharactersValidation: next
].

"applyCharactersValidation:"
count := text size.
valid := (count >= min) ifTrue: [ count <= max ] ifFalse: [ false ].
```

## Host / emitter notes

- Prefer declarative tint + MVU counts over Platforms/*.st.
- Optional later: per-`CharacterType` char predicates.
