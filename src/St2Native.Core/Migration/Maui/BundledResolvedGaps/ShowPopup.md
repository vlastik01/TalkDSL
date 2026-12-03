# Migration gap — ShowPopup

- **Category:** `Other`
- **Source:** `PopupSizingIssuesPage` Show Popup command
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#showPopup -> [
    | next |
    next := model at: #isPopupOpen putImmutable: true.
    next at: #status putImmutable: ('Popup in ' , (model at: #selectedContainer) asString)
].

#selectContainer -> [
    | next name |
    name := (msg at: #value) asString.
    next := model at: #selectedContainer putImmutable: name.
    next at: #status putImmutable: ('Container: ' , name)
].

#closePopup -> [
    (model
        at: #isPopupOpen putImmutable: false)
        at: #status putImmutable: 'Popup closed'
].
```

## Host / emitter notes

- Render with `Overlay` (page) + `ModalLayer` (scrim + `Card`).
- `onDismiss:` → `#closePopup` when outside tap should dismiss.
