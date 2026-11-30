# MAUI gap automation (base files only)

## Selection
- Process `MauiSamples/SampleMAUI/SampleMAUI-SmallSharp/MigrationGaps/<Name>.md` where `<Name>` has **no** `_<digits>` suffix.
- Skip `Foo_2.md`, `AvatarView_75.md`, etc. (siblings share the base subject once Resolved).
- Skip if markdown already has `Status: Resolved`.

## Per gap
1. Read the gap file (Suggested Smalltalk + Agent prompt).
2. Implement in `MauiSamples/SampleMAUI/SampleMAUI-SmallSharp/Shared/*.st` (`update:model:` / `view:dispatch:`).
3. Update the gap md: `- **Status:** Resolved …` + Implemented Smalltalk.
4. Add `BundledResolvedGaps/<Name>.md` when the pattern helps other projects.
5. If it's a missing widget with a clear stand-in (CheckBox→Switch, CarouselView→ListView), teach `SmallSharpMvuEmitter` and add a migrate test when cheap.
6. Commit on `develop` in TalkDSL/SmallSharp-complete. Push after a batch (not necessarily every gap). No PRs.

## Prefer
Declarative widget props / MVU over Platforms/*.st and `smallsharp.interop.json`.

## Generic first (reuse on other MAUI apps)
Do **not** treat Sample Shared `.st` as the only deliverable. Every parity fix should land in reusable layers when possible:

1. Live host + desktop emitter (widget props / events)
2. Interpreter helpers (shared string/number/mask logic)
3. `BuiltInClassCatalog` (new props)
4. `MauiInteractionHoister` (XAML Behavior / attached prop → attributes)
5. `SmallSharpMvuEmitter` (attributes → TalkDSL cascades)
6. `BundledResolvedGaps/<Name>.md` (Resolved + `#msg -> [ … ]` for remigrate stub fill)
7. Cheap migrate test in `tests/St2Native.Core.Tests/`

Hand-tune Sample Shared for Live demos, then ensure remigrate of a *new* MAUI app would get the same pattern without copy-paste.
