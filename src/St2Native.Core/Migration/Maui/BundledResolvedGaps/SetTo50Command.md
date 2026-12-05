# Migration gap — SetTo50Command

- **Category:** `Other`
- **Source:** `ProgressBarAnimationBehaviorViewModel.SetProgress(0.5)`
- **Message:** Unsupported `SetProgress` call in analyzed command body.
- **Status:** Resolved (bundled TalkDSL catalog). See `ProgressBar.md` for first-class `ProgressBar` chrome. Sibling `SetTo50Command_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#setTo50 -> [
    model at: #progress putImmutable: 0.5
].
#setTo50Command -> [
    model at: #progress putImmutable: 0.5
].
```

## Host / emitter notes

- Mirror `SetProgress(double)` as `at: #progress putImmutable:`.
- Wire `Button` `onTap: [ dispatch value: #setTo50 ]`.