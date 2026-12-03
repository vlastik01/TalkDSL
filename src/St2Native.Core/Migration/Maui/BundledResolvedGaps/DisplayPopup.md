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

- Keep the page under the popup: `Overlay` + page body + `ModalLayer` sheet.
- Position with `ModalLayer` `horizontalAlignment:` / `verticalAlignment:` (`#start` `#center` `#end` / `#top` `#bottom`).
- Optional `onDismiss:` → `#closePopup` for outside-tap dismiss (MAUI default).
