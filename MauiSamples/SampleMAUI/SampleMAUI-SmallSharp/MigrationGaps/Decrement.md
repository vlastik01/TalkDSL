# Migration gap — Decrement

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/BadgeViewModel.cs:27`
- **Message:** Complex conditional decrement.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#decrement -> [
    | n next |
    n := model at: #badgeCount.
    (n > 0) ifTrue: [
        next := model at: #badgeCount putImmutable: (n - 1).
        next at: #status putImmutable: ('Badge count: ' , (n - 1) asString)
    ] ifFalse: [ model ]
].
```

## Host / emitter notes

- Mirror MAUI guard; do not go below zero.
- See bundled `Increment.md` for paired `#increment`.

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/Decrement.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
