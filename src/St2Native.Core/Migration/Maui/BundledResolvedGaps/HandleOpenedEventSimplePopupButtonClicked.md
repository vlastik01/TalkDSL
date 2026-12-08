# Migration gap — HandleOpenedEventSimplePopupButtonClicked

- **Category:** `Other`
- **Source:** `PopupsPage` Opened Event Simple Popup / `OpenedEventSimplePopup.Opened`
- **Message:** MAUI `Opened` → `Task.Delay(1s)` → mutate Title/Message is imperative; MVU uses `Cmd delay:` + `#openedEventTick`.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
#sampleMsg -> [
    | inner |
    "Unwrap AppShell / Cmd delay envelopes. putImmutable keeps catalog fill non-hollow."
    inner := msg at: #msg.
    (inner == nil) ifTrue: [ ^ model at: #status putImmutable: (model at: #status) ].
    self update: inner model: model
].

#handleOpenedEventSimplePopupButtonClicked -> [
    | next |
    "MAUI OpenedEventSimplePopup: show, then Opened → Delay 1s → mutate Title/Message."
    next := model at: #isPopupOpen putImmutable: true.
    next := next at: #popupKind putImmutable: 'openedEvent'.
    next := next at: #popupTitle putImmutable: 'This Title Is About To Change'.
    next := next at: #popupBody putImmutable: 'This sample changes the title and message one second after the Popup''s Opened event'.
    next := next at: #allowOutsideDismiss putImmutable: true.
    next := next at: #pageOverlayBackgroundColor putImmutable: '#4D000000'.
    next := next at: #status putImmutable: 'This Title Is About To Change'.
    next withCmd: (Cmd delay: 1000 key: #openedEvent msg: #{ #type -> #sampleMsg. #msg -> #openedEventTick })
].

#openedEventTick -> [
    | next kind |
    ((model at: #isPopupOpen) == true) ifFalse: [ ^ model ].
    kind := (model at: #popupKind) asString.
    (kind = 'openedEvent') ifFalse: [ ^ model ].
    next := model at: #popupTitle putImmutable: 'Opened Event Popup'.
    next := next at: #popupBody putImmutable: 'The content of this popup was updated after the popup was rendered'.
    next at: #status putImmutable: 'Opened Event Popup'
].
```

## Host / emitter notes

- Card: white fill, cornerRadius 20, borderColor `#0000FF`, borderThickness 20, alignment center, width ~360 (MAUI `PopupOptions` RoundRectangle stroke).
- Wrap delay as `#sampleMsg` so AppShell can forward; page `#sampleMsg` unwraps when Live launches the page as root.
