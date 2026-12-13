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

App `init` includes `#navTransition -> #none`. Push/pop handlers call `NavStackChrome withNav: #push model: …` (or `#pop`). `view:` puts the nav bar outside; `NavStackChrome applyToScroll:` wraps the page `ScrollView` only.

Stack insert/remove without push/pop omit `withNav:`.