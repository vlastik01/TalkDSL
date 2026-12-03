# Migration gap — OnShowPopup

- **Category:** `Other`
- **Source:** `PopupSizingIssuesViewModel` (`new Popup()`, `ShowPopup`)
- **Message:** Unsupported popup construction + `ShowPopup`.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #padding -> 6.
    #margin -> 12.
    #isPopupOpen -> false.
    #status -> ''
}.

"In update:model:"
#showPopup -> [
    | next |
    next := model at: #isPopupOpen putImmutable: true.
    next at: #status putImmutable: ('Popup shown (padding ', (model at: #padding) asString, ', margin ', (model at: #margin) asString, ')')
].
#closePopup -> [
    model at: #isPopupOpen putImmutable: false
].
```

## Host / emitter notes

- When `(model at: #isPopupOpen)`, wrap page in `Overlay` + `ModalLayer` + `Card`.
- `onDismiss:` → `#closePopup` for light-dismiss.
