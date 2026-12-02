# Migration gap — DisplayPopup

- **Category:** `Other`
- **Source:** `PopupPositionPage` position arrows
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#displayPopup -> [
    | pos next |
    pos := (msg at: #value) asString.
    next := model at: #lastPopupPosition putImmutable: pos.
    next := next at: #isPopupOpen putImmutable: true.
    next at: #status putImmutable: ('Popup at ' , pos)
].
#closePopup -> [
    (model
        at: #isPopupOpen putImmutable: false)
        at: #status putImmutable: 'Popup closed'
].
```

## Host / emitter notes

- Live uses `Overlay` + `Card` for the popup shell.
