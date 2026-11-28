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
    #popupVisible -> false.
    #status -> ''
}.

"In update:model:"
#showPopup -> [
    | next |
    next := model at: #popupVisible putImmutable: true.
    next at: #status putImmutable: ('Popup shown (padding ', (model at: #padding) asString, ', margin ', (model at: #margin) asString, ')')
].
#dismissPopup -> [
    model at: #popupVisible putImmutable: false
].
```

## Host / emitter notes

- Render overlay `Card` when `(model at: #popupVisible)`; `onDismiss` → `#dismissPopup`.
- Pair with bundled popup style gaps for styling-only commands.