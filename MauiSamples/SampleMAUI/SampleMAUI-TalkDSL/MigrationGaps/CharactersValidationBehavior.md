# Migration gap — CharactersValidationBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/CharactersValidationBehaviorPage.xaml:73`
- **Message:** Custom Behavior 'CharactersValidationBehavior' on <Entry> was hoisted to ViewModel stub #behavior_CharactersValidationBehavior.
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`CharactersValidationBehaviorPageApp`). 2-column DockPanel settings rows, CharacterType cycle button (Picker stand-in), Valid/Invalid text tint. Sibling `_2` shares subject.

## Implemented Smalltalk

See `CharactersValidationBehaviorPageApp` and `BundledResolvedGaps/CharactersValidationBehavior.md`.

## Host / emitter notes

- DockPanel label `dock: #left; width: 220` + stretching field matches MAUI `Grid` `*` / `*` rows.
- Picker → white Button that cycles `#characterTypes` (no dropdown host yet).
