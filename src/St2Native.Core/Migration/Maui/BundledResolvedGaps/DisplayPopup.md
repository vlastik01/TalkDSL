# Migration gap — DisplayPopup

- **Category:** `Other`
- **Source:** `PopupPositionPage` position arrows
- **Status:** Resolved (bundled TalkDSL catalog).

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

"In view:dispatch: — MAUI 100×100 green popup at LayoutOptions"
align := self alignFor: (model at: #lastPopupPosition).
layer := ModalLayer new
    backgroundColor: '#00000000';
    horizontalAlignment: (align at: #h);
    verticalAlignment: (align at: #v);
    onDismiss: [ dispatch value: #closePopup ];
    add: (Card new
        width: 100;
        height: 100;
        padding: 0;
        cornerRadius: 8;
        backgroundColor: '#008000';
        borderColor: '#FFFFFF';
        borderThickness: 1;
        shadowColor: '#000000';
        shadowOpacity: 0.4;
        shadowRadius: 10;
        shadowOffset: '0,4';
        add: (Label new
            text: 'This Text Should Be Centered';
            alignment: #center;
            color: '#FFFFFF';
            fontSize: 12;
            yourself);
        yourself);
    yourself.
```

## Host / emitter notes

- Keep the page under the popup: `Overlay` + page body + `ModalLayer` sheet.
- Position with `ModalLayer` `horizontalAlignment:` / `verticalAlignment:` (`#start` `#center` `#end` / `#top` `#bottom`).
- Optional `onDismiss:` → `#closePopup` for outside-tap dismiss (MAUI default).
- Gallery drill-in: `PopupsPageApp` sets `#navigateTo` + `#drillModel` so Live entry `PopupsPageApp` hosts the page inline; `AppShellApp` still consumes `#navigateTo`.
