# Migration gap — ProgressBarAnimationBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/ProgressBarAnimationBehaviorPage.xaml:20`
- **Message:** Custom Behavior 'ProgressBarAnimationBehavior' on <ProgressBar> was hoisted to ViewModel stub #behavior_ProgressBarAnimationBehavior.
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`ProgressBarAnimationBehaviorPageApp`). `#setTo0` / `#setTo50` / `#setTo100` ease `#progress` over ~256ms. The bar is a white track `Card` and a `#90CAF9` fill whose width is `#progress * 360`.

## Implemented Smalltalk

See `ProgressBarAnimationBehaviorPageApp` in `Shared/CommunityToolkitMauiSample.st`. Same pattern is in `BundledResolvedGaps/ProgressBarAnimationBehavior.md`.

## Host / emitter notes

- A single `Card` child with `width:` stays left-aligned inside the track. Children without `width:` still stretch.
- Prefer that composed bar over Platforms/*.st.
