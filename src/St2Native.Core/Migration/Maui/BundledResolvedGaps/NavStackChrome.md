# TalkDSL — reusable `NavStackChrome` (NavigationPage slide)

- **Category:** `Navigation`
- **Status:** Resolved (bundled catalog). Copy `Shared/NavStackChrome.st` and `Shared/Anim.st` into any hierarchical NavigationPage MVU app.
- **Host:** Live + Android + Swift play `slideInFromRight` / `slideInFromLeft` on `animationKey:` via `Cmd animate:` (320 ms CubicEaseOut — same curve as Flyout).

## Implemented Smalltalk

```smalltalk
SmalltalkObject subclass: #NavStackChrome
    instanceVariableNames: ''
    classVariableNames: ''.

NavStackChrome class >> withNav: kind model: next [
    | animated |
    animated := next at: #navTransition putImmutable: kind.
    ^ animated withCmd: (Cmd animate: #navPage)
].

NavStackChrome class >> navAnimFor: model [
    | t |
    t := (model at: #navTransition) asString.
    (t = 'push') ifTrue: [ ^ Anim slideInFromRight ].
    (t = 'pop') ifTrue: [ ^ Anim slideInFromLeft ].
    ^ nil
].

NavStackChrome class >> applyToScroll: scroll model: model [
    ^ scroll
        animationKey: #navPage;
        animate: (self navAnimFor: model);
        yourself
].
```

App `init` includes `#navTransition -> #none`. Push/pop handlers call `NavStackChrome withNav: #push model: …` (or `#pop`). `view:` docks the nav bar at the top of a `DockPanel fillHeight: true` and puts the page body in the fill region, so star-row pages keep a bottom footer. `NavStackChrome applyToScroll:` animates that body.

Stack insert/remove without push/pop omit `withNav:`.

## Android two-page transition & scroll preservation

- `KotlinAndroidEmitter.cs` wraps root views in `TalkDSLNavPageHost(root, onChanged)`:
  - Push (`slideInFromRight`): previous page stays underneath (`zIndex = 0`) with `-30%` parallax and `0.14` dimming scrim while incoming page slides `+100% → 0%` in `320ms` (`CubicOut`).
  - Pop (`slideInFromLeft`): departing page stays on top (`zIndex = 1`) sliding `0% → +100%` while previous page slides back `-30% → 0%`.
  - `TalkDSLScrollPositions` preserves vertical `ScrollView` scroll offset per `pageKey` across push/pop.