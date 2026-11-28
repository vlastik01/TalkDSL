# Migration gap — OnReturnButtonTapped

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/CollectionViewPopupViewModel.cs:18`
- **Message:** Unsupported await expression: `await popupService.ClosePopupAsync<string>(navigation, SelectedTitle ?? string.Empty, token);`
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/OnReturnButtonTapped.md`; apply in Shared `CommunityToolkitMauiSample.st` — `CollectionViewPopupViewModel` pattern (`#onReturnButtonTapped`)). Sibling `OnReturnButtonTapped_*` gaps share subject.

## Implemented Smalltalk

Close-with-result → MVU `#popupResult` + dismiss flag (`CollectionViewPopup` pattern).

```smalltalk
"In init"
#selectedTitle -> ''.
#popupVisible -> true.
#popupResult -> ''.

"In update:model:"
#selectTitle -> [
    model at: #selectedTitle putImmutable: (msg at: #value) asString
].
#onReturnButtonTapped -> [
    | title |
    title := (model at: #selectedTitle) asString.
    ((title size) > 0)
        ifTrue: [
            (model
                at: #popupResult putImmutable: title
                at: #popupVisible putImmutable: false)
                at: #status putImmutable: ('Popup closed with: ' , title)
        ]
        ifFalse: [ model at: #status putImmutable: 'Select a title first' ]
].

"In view:dispatch:"
add: (ListView new
    onSelect: [ :item | dispatch value: #{ #type -> #selectTitle. #value -> item asString } ];
    yourself);
add: (Button new text: 'Return';
    onTap: [ dispatch value: #onReturnButtonTapped ];
    yourself);
```

## Host / emitter notes

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/OnReturnButtonTapped.md` when remigrating other projects.
