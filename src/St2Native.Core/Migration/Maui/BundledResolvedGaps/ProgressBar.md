# Migration gap — ProgressBar

- **Category:** `Other`
- **Source:** MAUI `ProgressBar`
- **Message:** Determinate fill via first-class TalkDSL `ProgressBar`; ControlGallery timer advances `#progress`.
- **Status:** Resolved (bundled TalkDSL catalog + `TalkDSLMvuEmitter`).

## Implemented Smalltalk

```smalltalk
"In init"
#progress -> 0.

"In subscriptions: model"
^ Sub key: #progressBar every: 100 dispatch: #progressTick

"In update:model:"
#progressTick -> [
    | p next |
    p := (model at: #progress) ifNil: [ 0 ].
    (p >= 1) ifTrue: [ ^ model ].
    next := p + 0.01.
    (next > 1) ifTrue: [ next := 1 ].
    model at: #progress putImmutable: next
].

"In view:dispatch:"
add: (ProgressBar new
    progress: (model at: #progress);
    height: 8;
    foregroundColor: '#512BD4';
    yourself);
add: (Label new
    text: (((model at: #progress) asPercent0) , ' complete');
    yourself).
```

Button-driven demos still use `#setTo0` / `#setTo50` / `#setTo100` (see `SetTo0Command.md`).

## Host / emitter notes

- Track `#progress` 0.0–1.0 in MVU; host maps `progress:` onto Avalonia `ProgressBar.Value`.
- `asPercent0` implements MAUI `{0:P0}` (`0.5` → `"50%"`).
- ControlGallery shell seeds `#progress` and subscribes while `#progressBarDemo` is on the stack.
