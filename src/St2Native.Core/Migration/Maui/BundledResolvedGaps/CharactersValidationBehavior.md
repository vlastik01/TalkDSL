# Migration gap — CharactersValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `CharactersValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_CharactersValidationBehavior`; no native validator in MVP.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `CharactersValidationBehavior_*` share subject.

## Implemented Smalltalk

MAUI page is a 2-column settings `Grid` plus two validating `Entry`s. TalkDSL:

- Settings rows: `DockPanel` with label `dock: #left; width: 220` and a stretching field.
- `Picker` → modal `Overlay` / `ModalLayer` sheet with `ListView` + Done.
- Validate on change: `text countCharacterType: characterType` then min/max (MAUI flag predicates). Tint Valid/Invalid.

```smalltalk
count := text asString countCharacterType: (model at: #characterType).
min := minStr asString asInteger.
max := maxStr asString asInteger.
valid := (count >= min) ifTrue: [ count <= max ] ifFalse: [ false ].
```

## Host / emitter notes

- Prefer declarative tint + DockPanel / Overlay over Platforms/*.st.
- Interpreter `String>>countCharacterType:` mirrors CommunityToolkit `CharacterType` flags (UppercaseLetter, Digit, …).
