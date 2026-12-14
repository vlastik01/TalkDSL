# Migration gap — DisplayAlert / ActionSheet / Prompt

- **Category:** `Navigation`
- **Source:** MAUI `DisplayAlertAsync` / `DisplayActionSheetAsync` / `DisplayPromptAsync`
- **Status:** Resolved (bundled catalog pattern for Live)
- **Message:** Native page popups are not declarative widgets; remigrate as MVU `#popupKind` + `ModalLayer`.

## Implemented Smalltalk

Keep popup chrome in the shell model (`#popupKind`, `#popupTitle`, `#popupMessage`, `#popupAccept`, `#popupCancel`, `#popupActions`, `#promptValue`). Open handlers set `#popupKind`; `view:` wraps the page in `Overlay` + `ModalLayer` when `#popupKind` is not `#none`. Accept / cancel / action messages write the Result label then clear `#popupKind`.

```smalltalk
#alertSimpleClicked -> [
    | next |
    next := model at: #popupKind putImmutable: #alertSimple.
    next := next at: #popupTitle putImmutable: 'Alert'.
    next := next at: #popupMessage putImmutable: 'You have been alerted'.
    next at: #popupAccept putImmutable: 'OK'
].

#alertYesNoClicked -> [
    | next |
    next := model at: #popupKind putImmutable: #alertYesNo.
    next := next at: #popupTitle putImmutable: 'Question?'.
    next := next at: #popupMessage putImmutable: 'Would you like to play a game'.
    next := next at: #popupAccept putImmutable: 'Yes'.
    next at: #popupCancel putImmutable: 'No'
].

#actionSheetSimpleClicked -> [
    | next |
    next := model at: #popupKind putImmutable: #actionSimple.
    next := next at: #popupTitle putImmutable: 'ActionSheet: Send to?'.
    next := next at: #popupCancel putImmutable: 'Cancel'.
    next := next at: #popupDestructive putImmutable: ''.
    next at: #popupActions putImmutable: (((#( ) addImmutable: 'Email') addImmutable: 'Twitter') addImmutable: 'Facebook')
].

#actionSheetCancelDeleteClicked -> [
    | next |
    next := model at: #popupKind putImmutable: #actionDelete.
    next := next at: #popupTitle putImmutable: 'ActionSheet: SavePhoto?'.
    next := next at: #popupCancel putImmutable: 'Cancel'.
    next := next at: #popupDestructive putImmutable: 'Delete'.
    next at: #popupActions putImmutable: ((#( ) addImmutable: 'Photo Roll') addImmutable: 'Email')
].

#question1ButtonClicked -> [
    | next |
    next := model at: #popupKind putImmutable: #prompt1.
    next := next at: #popupTitle putImmutable: 'Question 1'.
    next := next at: #popupMessage putImmutable: 'What''s your name?'.
    next at: #promptValue putImmutable: ''
].

#question2ButtonClicked -> [
    | next |
    next := model at: #popupKind putImmutable: #prompt2.
    next := next at: #popupTitle putImmutable: 'Question 2'.
    next := next at: #popupMessage putImmutable: 'What''s 5 + 5?'.
    next at: #promptValue putImmutable: '10'
].

#popupAccept -> [
    | kind next name ans |
    kind := (model at: #popupKind) asString.
    (kind = 'alertSimple') ifTrue: [
        next := model at: #alertResult putImmutable: 'The alert was closed.'.
        ^ next at: #popupKind putImmutable: #none
    ].
    (kind = 'alertYesNo') ifTrue: [
        next := model at: #alertResult putImmutable: 'Answer: true (Yes)'.
        ^ next at: #popupKind putImmutable: #none
    ].
    (kind = 'prompt1') ifTrue: [
        name := (model at: #promptValue) asString.
        next := model.
        (name size > 0) ifTrue: [
            next := next at: #question1Result putImmutable: ('Hello ' , name , '.')
        ].
        ^ next at: #popupKind putImmutable: #none
    ].
    (kind = 'prompt2') ifTrue: [
        ans := (model at: #promptValue) asString.
        next := model.
        (ans size > 0) ifTrue: [
            next := next at: #question2Result putImmutable: ((ans = '10') ifTrue: [ 'Correct.' ] ifFalse: [ 'Incorrect.' ])
        ].
        ^ next at: #popupKind putImmutable: #none
    ].
    model at: #popupKind putImmutable: #none
].

#popupCancel -> [
    | kind next |
    kind := (model at: #popupKind) asString.
    (kind = 'alertYesNo') ifTrue: [
        next := model at: #alertResult putImmutable: 'Answer: false (No, or dismissed)'.
        ^ next at: #popupKind putImmutable: #none
    ].
    ((kind = 'actionSimple') or: [ kind = 'actionDelete' ]) ifTrue: [
        next := model at: #actionResult putImmutable: 'Canceled, or dismissed without a choice.'.
        ^ next at: #popupKind putImmutable: #none
    ].
    model at: #popupKind putImmutable: #none
].

#popupAction -> [
    | action next |
    action := (msg at: #value) asString.
    next := model at: #actionResult putImmutable: ('Action: ' , action).
    next at: #popupKind putImmutable: #none
].

#popupDestructive -> [
    | next |
    next := model at: #actionResult putImmutable: 'Action: Delete'.
    next at: #popupKind putImmutable: #none
].
```

View when `#popupKind` is not `#none`:

```smalltalk
Overlay new
    add: pageBody;
    add: (ModalLayer new
        backgroundColor: '#66000000';
        onDismiss: [ dispatch value: #popupCancel ];
        yourself);
    yourself
```

TabbedPage hosts keep `#selectedTab` and a bottom floating pill tab bar; page bodies stay declarative.

## Host notes

Live uses `ModalLayer` (scrim + sheet). Action sheets use `verticalAlignment: #end`; alerts/prompts stay `#center`. Overlay must **stretch** `ModalLayer` (do not apply sheet `verticalAlignment:` to the layer itself — that bands the scrim).

Mac Catalyst `DisplayAlert` chrome on Live: frosted `#F2F2F7` card, `cornerRadius: 28`, soft `shadow*`, full-width `#E5E5EA` capsule buttons (dark / `#007AFF` text) — not brand-purple primary buttons.

Material Icons from `{x:Static MaterialIcons.*}` map to font codepoints in `TalkDSLMvuEmitter.ResolveMaterialIconLiteral`.
