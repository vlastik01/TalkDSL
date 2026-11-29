# Migration gap — CharactersValidationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `CharactersValidationBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_CharactersValidationBehavior`; no native validator in MVP.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `CharactersValidationBehavior_*` share subject.

## Implemented Smalltalk

MAUI page is a 2-column settings `Grid` plus two validating `Entry`s. TalkDSL stand-in:

- Settings rows: `DockPanel` with label `dock: #left; width: 220` and a stretching field (MAUI `*` / `*` columns).
- `Picker` → white `Button` showing `#characterType`; tap cycles the enum list.
- Validate on change: compare text `size` to `#minCount` / `#maxCount` (Any semantics), tint `foregroundColor:` green / IndianRed.

```smalltalk
settingsRow: labelText field: field [
    ^ DockPanel new
        height: 44;
        horizontalSpacing: 8;
        add: (Label new text: labelText; dock: #left; width: 220; alignment: #center; yourself);
        add: field;
        yourself
]

"CharacterType Picker stand-in"
add: (self
    settingsRow: 'CharacterType'
    field: (Button new
        text: (model at: #characterType) asString;
        backgroundColor: '#FFFFFF';
        foregroundColor: '#1C1C1E';
        alignment: #stretch;
        onTap: [ dispatch value: #cycleCharacterType ];
        yourself)).

"Validate (Any semantics)"
count := text asString size.
min := minStr asString asInteger.
max := maxStr asString asInteger.
valid := (count >= min) ifTrue: [ count <= max ] ifFalse: [ false ].
```

## Host / emitter notes

- Prefer declarative tint + DockPanel rows over Platforms/*.st.
- Optional later: per-`CharacterType` char predicates (Digit / Letter / …).
