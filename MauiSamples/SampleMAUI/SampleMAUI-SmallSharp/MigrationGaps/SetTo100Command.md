# Migration gap — SetTo100Command

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/ProgressBarAnimationBehaviorViewModel.cs:1`
- **Message:** Unsupported C# statement: `SetProgress(1);`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `ProgressBarAnimationBehaviorPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

Sets `#progress` to `1.0` for 100%.

```smalltalk
"In update:model:"
#setTo100 -> [
    | next |
    next := model at: #progress putImmutable: 1.0.
    next at: #status putImmutable: 'Progress 100%'
].
```

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/SetTo100Command.md`).
