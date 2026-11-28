# Migration gap — ProgressBar

- **Category:** `Other`
- **Source:** MAUI `ProgressBar` / `ProgressBarAnimationBehavior`
- **Message:** No first-class `ProgressBar` in MVP; placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `ProgressBar_*` share subject.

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
add: (HorizontalStack new
    spacing: 0;
    add: (Card new
        height: 8;
        width: 300;
        backgroundColor: '#E0E0E0';
        add: (Card new
            height: 8;
            width: ((model at: #progress) * 300);
            backgroundColor: '#1976D2';
            yourself);
        yourself);
    yourself).
```

## Host / emitter notes

- Track `#progress` 0.0–1.0 in MVU; compose track + fill with nested `Card`.
- `ProgressBarAnimationBehavior` → `withCmd: (Cmd animate: …)` on width if needed.