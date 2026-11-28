# Migration gap — ProgressBarAnimationBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/ProgressBarAnimationBehaviorPage.xaml:20`
- **Message:** Custom Behavior 'ProgressBarAnimationBehavior' on <ProgressBar> was hoisted to ViewModel stub #behavior_ProgressBarAnimationBehavior.
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/ProgressBarAnimationBehavior.md`; apply in Shared `CommunityToolkitMauiSample.st` — `ProgressBarAnimationBehaviorPageApp` (`#setProgress`)). Sibling `ProgressBarAnimationBehavior_*` gaps share subject.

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

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/ProgressBarAnimationBehavior.md` when remigrating other projects.
