# Migration gap — SetTo100Command

- **Category:** `Other`
- **Source:** `ProgressBarAnimationBehaviorViewModel.SetProgress(1)`
- **Message:** Unsupported C# statement: `SetProgress(1);`
- **Status:** Resolved (bundled SmallSharp catalog).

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

- Prefer declarative MVU in `ProgressBarAnimationBehaviorPageApp` over Platforms/*.st.
- Catalog symbol: `#setTo100` (also ` #todoGap` when subject matches).
