# Migration gap — MaskedBehavior

- **Category:** `Behavior`
- **Source:** MAUI `MaskedBehavior` on `Entry`
- **Message:** Hoisted stub `#behavior_MaskedBehavior`.
- **Status:** Resolved — Live applies masks via `String>>applyInputMask:` / `applyInputMask:unmaskedCharacter:`.

## Implemented Smalltalk

```smalltalk
#behavior_MaskedBehavior -> [
    | raw masked |
    raw := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
    masked := raw applyInputMask: 'XX-XX-XX'.
    model at: #maskedText putImmutable: masked
].

#setSortXx -> [
    | raw masked |
    raw := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
    masked := raw applyInputMask: 'XX-XX-XX'.
    model at: #sortXx putImmutable: masked
].

#setSortAa -> [
    | raw masked |
    raw := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
    masked := raw applyInputMask: 'AA-AA-AA' unmaskedCharacter: 'A'.
    model at: #sortAa putImmutable: masked
].
```

Sample fields: sort `XX-XX-XX` / `AA-AA-AA`, card, date, time, SSN, phone — each with `onChange:` + hint label.

## Host / emitter notes

- Interpreter mirrors CommunityToolkit `ApplyMask` / `RemoveMask` (literal chars inserted; `X` or custom unmasked slots).
- Prefer MVU bound `TextField text:` over Platforms/*.st.
