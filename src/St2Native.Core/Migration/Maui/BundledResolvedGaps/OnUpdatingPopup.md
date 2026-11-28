# Migration gap — OnUpdatingPopup

- **Category:** `Other`
- **Source:** MAUI `PopupsViewModel` `ShowPopupAsync<UpdatingPopupViewModel>`
- **Message:** Unsupported await show updating popup.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `OnUpdatingPopup_*` share subject.

## Implemented Smalltalk

`#updatingPopup` toggles overlay + `#updateMessage` (`PopupsPageApp`).

```smalltalk
"In init"
#updatingPopupVisible -> false.
#updateMessage -> 'Ready'.

"In update:model:"
#updatingPopup -> [
    (model
        at: #updatingPopupVisible putImmutable: true
        at: #updateMessage putImmutable: 'Loading…')
        at: #status putImmutable: 'updatingPopup fired'
].
#applyPopupUpdate -> [
    model at: #updateMessage putImmutable: (msg at: #value) asString
].
#dismissUpdatingPopup -> [
    model at: #updatingPopupVisible putImmutable: false
].

"In view:dispatch:"
onTap: [ dispatch value: #updatingPopup ];
```

## Host / emitter notes

- Model popup content with `Card` + `Label` text `(model at: #updateMessage)`.