# Migration gap — HandleReturnResultPopupButtonClicked

- **Category:** `Other`
- **Source:** `PopupsPage` Handle Return Result Popup / `ReturnResultPopup`
- **Message:** MAUI `ShowPopupAsync` → `DisplayAlert("Popup Result Returned", …)` after CLOSE or outside dismiss.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
#handleReturnResultPopupButtonClicked -> [
    | next |
    next := model at: #isPopupOpen putImmutable: true.
    next := next at: #popupKind putImmutable: 'returnResult'.
    next := next at: #popupTitle putImmutable: 'Return Result Popup'.
    next := next at: #popupBody putImmutable: 'This popup returns a value when it is dismissed. The value varies depending if you tap on the CLOSE button or dismiss the popup by tapping outside its bounds.'.
    next := next at: #allowOutsideDismiss putImmutable: true.
    next at: #status putImmutable: 'Return Result Popup'
].

#closeReturnResult -> [
    | next body |
    "MAUI CloseAsync('Close button tapped') then DisplayAlert."
    next := model at: #isPopupOpen putImmutable: false.
    body := 'Result: Close button tapped'.
    next := next at: #isAlertOpen putImmutable: true.
    next := next at: #alertTitle putImmutable: 'Popup Result Returned'.
    next := next at: #alertBody putImmutable: body.
    next at: #status putImmutable: ('Popup Result Returned — ' , body)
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

#closeAlert -> [
    (model
        at: #isAlertOpen putImmutable: false)
        at: #status putImmutable: (model at: #alertBody)
].
```

## Host / emitter notes

- After popup closes, show `ModalLayer` + Card alert (`#isAlertOpen`) mimicking `DisplayAlertAsync`.
- Seed `#isAlertOpen` / `#alertTitle` / `#alertBody` from ViewModel properties on migrate.
- CLOSE button on the return-result sheet dispatches `#closeReturnResult`.
