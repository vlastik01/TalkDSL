# TalkDSL — reusable `ModalPageChrome` (PushModalAsync slide)

- **Category:** `Navigation`
- **Status:** Resolved (bundled catalog). Copy `Shared/ModalPageChrome.st` and `Shared/Anim.st` into any PushModalAsync MVU app.
- **Host:** Live plays `#slideUp` / `#slideDown` on `animationKey: #modalPage` via `Cmd animate:`. `#to -> 0` uses the page height (full-screen modal) and stays **opaque** (no fade) — same as MAUI `PushModalAsync` / `PopModalAsync`. Dismiss keeps the modal page until `#modalPopFinished` after 320 ms.
- **Stacking:** Shell `view:` must keep the underlying page via `stackBase:modal:model:` (Overlay). Replacing the tree with only the modal leaves a blank host behind the slide.

## Implemented Smalltalk

```smalltalk
SmalltalkObject subclass: #ModalPageChrome
    instanceVariableNames: ''
    classVariableNames: ''.

ModalPageChrome class >> withModal: kind model: next [
    | animated |
    animated := next at: #modalTransition putImmutable: kind.
    ^ animated withCmd: (Cmd animate: #modalPage)
].

ModalPageChrome class >> withModalPop: next [
    | primed |
    primed := next at: #modalTransition putImmutable: #pop.
    ^ primed withCmd: (Cmd batch: #(
        (Cmd animate: #modalPage)
        (Cmd delay: 320 key: #modalPop msg: #modalPopFinished)
    ))
].

ModalPageChrome class >> modalAnimFor: model [
    | t |
    t := (model at: #modalTransition) asString.
    (t = 'push') ifTrue: [ ^ Anim modalSlideUp ].
    (t = 'pop') ifTrue: [ ^ Anim modalSlideDown ].
    ^ nil
].

ModalPageChrome class >> applyToPage: page model: model [
    ^ page
        animationKey: #modalPage;
        animate: (self modalAnimFor: model);
        yourself
].

ModalPageChrome class >> stackBase: basePage modal: modalPage model: model [
    "MAUI PushModalAsync keeps the underlying page; slide the modal over it (opaque, no scrim)."
    ^ Overlay new
        add: basePage;
        add: (self applyToPage: modalPage model: model);
        yourself
].
```

App `init` includes `#modalTransition -> #none`. Open handlers call `ModalPageChrome withModal: #push model: …`. Dismiss / pop call `withModalPop:` (do not flip `#page` yet). `#modalPopFinished` sets `#page` back to the list and `#modalTransition -> #none`. Shell `view:` uses `stackBase:modal:model:` so the list stays under the sliding modal.
