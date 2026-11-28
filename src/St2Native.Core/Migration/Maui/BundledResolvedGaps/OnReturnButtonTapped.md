# Migration gap — OnReturnButtonTapped

- **Category:** `Other`
- **Source:** MAUI `CollectionViewPopupViewModel.OnReturnButtonTapped`
- **Message:** Unsupported `await popupService.ClosePopupAsync<string>(...)`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `OnReturnButtonTapped_*` share subject.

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

- `CanExecute` → enable Return when `(model at: #selectedTitle) size > 0`.