# Migration gap — OnUpdatingPopup

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/PopupsViewModel.cs:27`
- **Message:** Unsupported await expression: `await popupService.ShowPopupAsync<UpdatingPopupViewModel>(currentNavigation);`
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/OnUpdatingPopup.md`; apply in Shared `CommunityToolkitMauiSample.st` — `PopupsPageApp` (`#updatingPopup`)). Sibling `OnUpdatingPopup_*` gaps share subject.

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

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/OnUpdatingPopup.md` when remigrating other projects.
