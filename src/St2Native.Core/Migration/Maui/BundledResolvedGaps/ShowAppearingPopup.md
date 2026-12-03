# Migration gap — ShowAppearingPopup

- **Category:** `Other`
- **Source:** `ShowPopupInOnAppearingPage` one-shot appear popup
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#showAppearingPopup -> [
    | next |
    ((model at: #hasPopupBeenShown) == true) ifTrue: [ ^ model ].
    next := model at: #hasPopupBeenShown putImmutable: true.
    next := next at: #isPopupOpen putImmutable: true.
    next at: #status putImmutable: 'Appearing popup shown once'
].

#closePopup -> [
    (model
        at: #isPopupOpen putImmutable: false)
        at: #status putImmutable: 'Popup closed (will not re-show)'
].
```

## Host / emitter notes

- Init should seed `#hasPopupBeenShown -> false` and schedule `Cmd delay` → `#showAppearingPopup`.
- View: `Overlay` + page + `ModalLayer` (`onDismiss:` → `#closePopup`).
