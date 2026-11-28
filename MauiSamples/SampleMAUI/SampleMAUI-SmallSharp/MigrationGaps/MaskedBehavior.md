# Migration gap — MaskedBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/MaskedBehaviorPage.xaml:18`
- **Message:** Custom Behavior 'MaskedBehavior' on <Entry> was hoisted to ViewModel stub #behavior_MaskedBehavior.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `MaskedBehaviorPageApp` — Shared merge deferred (batch collision guard).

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

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Behavior).
Resolved in batch-4 catalog (`BundledResolvedGaps/MaskedBehavior.md`).
