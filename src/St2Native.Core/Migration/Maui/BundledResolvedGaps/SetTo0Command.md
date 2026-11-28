# Migration gap — SetTo0Command

- **Category:** `Other`
- **Source:** `ProgressBarAnimationBehaviorViewModel.SetProgress(0)`
- **Message:** Unsupported `SetProgress(0)` call.
- **Status:** Resolved (bundled SmallSharp catalog). Pair with bundled `ProgressBarAnimationBehavior.md`.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#setTo0 -> [
  (model at: #progress putImmutable: 0.0)
    at: #status putImmutable: 'Progress set to 0'
].
#setTo50 -> [
  (model at: #progress putImmutable: 0.5)
    at: #status putImmutable: 'Progress set to 50%'
].
#setTo100 -> [
  (model at: #progress putImmutable: 1.0)
    at: #status putImmutable: 'Progress set to 100%'
].
```

## Host / emitter notes

- Bind composed progress `Card` width to `#progress` (see `ProgressBarAnimationBehavior.md`).