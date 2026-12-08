# Migration gap — HandleSimplePopupButtonClicked

- **Category:** `Other`
- **Source:** `PopupsPage` Simple Popup button / sibling popup openers
- **Message:** Imperative `ShowPopupAsync` not available in MVP.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `Handle*Popup*` openers share this shell.

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #isPopupOpen -> false.
    #popupKind -> ''.
    #popupTitle -> ''.
    #popupBody -> ''.
    #allowOutsideDismiss -> true.
    #pageOverlayBackgroundColor -> '#33000000'.
    #status -> ''.
    #navigateTo -> ''
}.

#handleSimplePopupButtonClicked -> [
    | next |
    next := model at: #isPopupOpen putImmutable: true.
    next := next at: #popupKind putImmutable: 'simple'.
    next := next at: #popupTitle putImmutable: 'Simple Popup'.
    next := next at: #popupBody putImmutable: 'This is a popup where this text is being passed in using IQueryAttributable'.
    next := next at: #allowOutsideDismiss putImmutable: true.
    next at: #status putImmutable: 'Simple Popup'
].

#closePopup -> [
    (model
        at: #isPopupOpen putImmutable: false)
        at: #status putImmutable: 'Popup closed'
].

#closePopupOutside -> [
    | kind next body |
    kind := (model at: #popupKind) asString.
    next := model at: #isPopupOpen putImmutable: false.
    (kind = 'returnResult') ifTrue: [
        body := 'Result: Closed without the CLOSE button'.
        next := next at: #isAlertOpen putImmutable: true.
        next := next at: #alertTitle putImmutable: 'Popup Result Returned'.
        next := next at: #alertBody putImmutable: body.
        ^ next at: #status putImmutable: ('Popup Result Returned — ' , body)
    ].
    next at: #status putImmutable: 'Popup closed'
].
```


## Host / emitter notes

- Gallery buttons stay on the page; open state wraps with `Overlay` + `ModalLayer` + kind-specific `Card`.
- When `#allowOutsideDismiss`, set `ModalLayer onDismiss:` → `#closePopupOutside`.
- Drill-in samples use `#navigateTo` (PopupPosition / Layout / Sizing / Style / OnAppearing).
