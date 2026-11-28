# Migration gap — MaskedBehavior

- **Category:** `Behavior`
- **Source:** MAUI `MaskedBehavior` on `Entry`
- **Message:** Custom Behavior 'MaskedBehavior' on <Entry> was hoisted to ViewModel stub #behavior_MaskedBehavior.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Stores masked `#entryText` from `onChange:` payload.

```smalltalk
"In update:model:"
#behavior_MaskedBehavior -> [
    | raw masked next |
    raw := ((msg at: #value) == nil) ifTrue: [ '' ] ifFalse: [ (msg at: #value) asString ].
    masked := raw copyReplaceAll: '-' with: 'X'.
    next := model at: #entryText putImmutable: masked.
    next at: #status putImmutable: ('Masked: ' , masked)
].
```

## Host / emitter notes

- Prefer declarative MVU in `MaskedBehaviorPageApp` over Platforms/*.st.
- Catalog symbol: `#behavior_MaskedBehavior` (also ` #todoGap` when subject matches).
