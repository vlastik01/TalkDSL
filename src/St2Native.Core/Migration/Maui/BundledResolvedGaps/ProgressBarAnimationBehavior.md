# Migration gap — ProgressBarAnimationBehavior

- **Category:** `Behavior`
- **Source:** MAUI `ProgressBarAnimationBehavior` on `ProgressBar`
- **Message:** Hoisted stub `#behavior_ProgressBarAnimationBehavior`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `ProgressBarAnimationBehavior_*` share subject.

## Implemented Smalltalk

`ProgressBar` → `Card` track + inner bar width from `#progress`; buttons set progress with optional `Cmd animate:`.

```smalltalk
"In init — ProgressBarAnimationBehaviorPageApp"
#progress -> 0.0.

"In update:model:"
#setProgress -> [
    (model at: #progress putImmutable: (msg at: #value))
        withCmd: (Cmd animate: #progressBar)
].
#behavior_ProgressBarAnimationBehavior -> [
    model at: #status putImmutable: 'ProgressBar animation behavior attached'
].

"In view:dispatch:"
add: (Card new height: 8; alignment: #stretch; backgroundColor: '#E0E0E0';
    add: (Card new
        width: ((model at: #progress) * 200) asInteger;
        height: 8;
        backgroundColor: '#1976D2';
        yourself);
    yourself);
onTap: [ dispatch value: #{ #type -> #setProgress. #value -> 0.5 } ];
```

## Host / emitter notes

- Prefer composed `Card` bar over Platforms/*.st ProgressBar host.