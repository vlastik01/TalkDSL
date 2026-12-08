# Migration gap — ProgressBar

- **Category:** `Other`
- **Source:** MAUI `ProgressBar`
- **Message:** Determinate fill via first-class TalkDSL `ProgressBar`.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `ProgressBar_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#setTo0 -> [
    model at: #progress putImmutable: 0.0
].
#setTo50 -> [
    model at: #progress putImmutable: 0.5
].
#setTo100 -> [
    model at: #progress putImmutable: 1.0
].

"In view:dispatch:"
add: (ProgressBar new
    progress: (model at: #progress);
    height: 8;
    foregroundColor: '#1976D2';
    yourself).
```

## Host / emitter notes

- Track `#progress` 0.0–1.0 in MVU; host maps `progress:` onto Avalonia `ProgressBar.Value`.
- Fresh migrate emits `ProgressBar new progress: (model at: #progress)` from MAUI `Progress="{Binding Progress}"`.
- `ProgressBarAnimationBehavior` still animates `#progress` via `Cmd` ticks; the view binds the same prop.
