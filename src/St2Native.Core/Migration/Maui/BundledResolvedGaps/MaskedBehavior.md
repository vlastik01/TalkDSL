# Migration gap — MaskedBehavior

- **Category:** `Behavior`
- **Source:** MAUI `MaskedBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_MaskedBehavior`.
- **Status:** Resolved — Live applies masks via `String>>applyInputMask:` / `applyInputMask:unmaskedCharacter:`.

## Implemented Smalltalk

```smalltalk
masked := raw applyInputMask: 'XX-XX-XX'.
masked := raw applyInputMask: 'AA-AA-AA' unmaskedCharacter: 'A'.

#setSortXx -> [
    self setMasked: #sortXx mask: 'XX-XX-XX' unmasked: 'X' msg: msg model: model
].
```

Sample fields: sort `XX-XX-XX` / `AA-AA-AA`, card, date, time, SSN, phone — each with `onChange:` + hint label.

## Host / emitter notes

- Interpreter mirrors CommunityToolkit `ApplyMask` / `RemoveMask` (literal chars inserted; `X` or custom unmasked slots).
- Prefer MVU bound `TextField text:` over Platforms/*.st.
