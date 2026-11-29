# Migration gap — ProgressBarAnimationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `ProgressBarAnimationBehavior` on `ProgressBar`
- **Message:** Hoisted stub `#behavior_ProgressBarAnimationBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `ProgressBarAnimationBehavior_*` share subject.

## Implemented Smalltalk

`ProgressBar` → white `Card` track plus an inner `Card` whose `width:` is `#progress * 360`. Buttons ease `#progress` toward 0, 0.5, or 1 over 16 steps of 16ms (MAUI `Length="250"`). A new tap reuses `Cmd` key `#progressAnim`, which cancels the previous run.

```smalltalk
"In init"
#progress -> 0.0.
#progressFrom -> 0.0.
#progressTarget -> 0.0.
#progressStep -> 0.

"In update:model:"
#setTo50 -> [
    self beginProgress: 0.5 model: model status: 'Progress set to 50'
].
#tickProgress -> [
    step := (model at: #progressStep) + 1.
    from := model at: #progressFrom.
    target := model at: #progressTarget.
    shown := (step >= 16)
        ifTrue: [ target ]
        ifFalse: [ from + ((target - from) * (step / 16.0)) ].
    next := model at: #progress putImmutable: shown.
    next := next at: #progressStep putImmutable: step.
    (step >= 16)
        ifTrue: [ next ]
        ifFalse: [ next withCmd: (self sampleDelay: 16 key: #progressAnim msg: #tickProgress) ]
].

"In view:dispatch: — inner width must stay left-aligned inside the track"
add: (Card new
    width: 360;
    height: 12;
    padding: 0;
    cornerRadius: 4;
    backgroundColor: '#FFFFFF';
    add: (Card new
        width: ((model at: #progress) * 360);
        height: 12;
        padding: 0;
        cornerRadius: 4;
        backgroundColor: '#90CAF9';
        yourself);
    yourself).
```

## Host / emitter notes

- Prefer composed `Card` bar over Platforms/*.st ProgressBar host.
- A single `Card` child with `width:` stays left-aligned. Children without `width:` still stretch.