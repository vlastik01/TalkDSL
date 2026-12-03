# Migration gap — DisplayImplicitStylePopup

- **Category:** `Other`
- **Source:** `StylePopupPage` style demo buttons
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#displayImplicitStylePopup -> [
    | next |
    next := model at: #isPopupOpen putImmutable: true.
    next := next at: #popupTitle putImmutable: 'Implicit Style'.
    next := next at: #popupBody putImmutable: 'Styled via implicit Popup Style resource.'.
    next := next at: #popupAccent putImmutable: '#1565C0'.
    next at: #status putImmutable: 'Implicit Style'
].

#displayExplicitStylePopup -> [
    | next |
    next := model at: #isPopupOpen putImmutable: true.
    next := next at: #popupTitle putImmutable: 'Explicit Style'.
    next := next at: #popupBody putImmutable: 'Styled via an explicit Style key.'.
    next := next at: #popupAccent putImmutable: '#2E7D32'.
    next at: #status putImmutable: 'Explicit Style'
].

#displayDynamicStylePopup -> [
    | next |
    next := model at: #isPopupOpen putImmutable: true.
    next := next at: #popupTitle putImmutable: 'Dynamic Style'.
    next := next at: #popupBody putImmutable: 'Dynamic style applied via MVU accent.'.
    next := next at: #popupAccent putImmutable: '#6A1B9A'.
    next at: #status putImmutable: 'Dynamic Style'
].

#closePopup -> [
    (model
        at: #isPopupOpen putImmutable: false)
        at: #status putImmutable: 'Popup closed'
]

"View when open:"
^ Overlay new
    add: body;
    add: (ModalLayer new
        backgroundColor: '#66000000';
        onDismiss: [ dispatch value: #closePopup ];
        add: (Card new
            borderColor: (model at: #popupAccent);
            add: sheet;
            yourself);
        yourself);
    yourself.
```

## Host / emitter notes

- Live uses `Overlay` + `Card` with `#popupAccent` for style demos.
