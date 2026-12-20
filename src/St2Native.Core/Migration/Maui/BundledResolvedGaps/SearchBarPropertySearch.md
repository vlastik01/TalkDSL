# Migration gap — SearchBarPropertySearch

- **Category:** `Other`
- **Source:** MAUI ControlGallery `SearchBarDemoPage` (`SearchButtonPressed` + `resultsLabel`)
- **Message:** SearchBar had no text/onSubmit wiring; results stayed static.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

ControlGallery-style property name search via curated `searchMauiProperties` (Live does not load `Microsoft.Maui.Controls`).

```smalltalk
"In init"
#searchQuery -> ''.
#searchResults -> 'Results appear here. Try searching for Color or Margin.'.

"In update:model:"
#setSearchQuery -> [
    model at: #searchQuery putImmutable: (msg at: #value) asString
].
#search -> [
    model at: #searchResults putImmutable: ((model at: #searchQuery) asString searchMauiProperties)
].

"In view:dispatch:"
add: (TextField new
    searchBar;
    placeholder: '.NET MAUI property';
    text: (model at: #searchQuery) asString;
    onChange: [ :val | dispatch value: #{ #type -> #setSearchQuery. #value -> val } ];
    onSubmit: [ dispatch value: #search ];
    yourself);
add: (Label new
    text: (((model at: #searchResults) == nil) ifTrue: [ 'Results appear here. Try searching for Color or Margin.' ] ifFalse: [ (model at: #searchResults) asString ]);
    yourself);
```

## Host / emitter notes

- `searchBar` chrome: leading magnifier + trailing Clear (×) when text is present (Live / desktop / Swift / Kotlin).
- `SearchButtonPressed` → `onSubmit:` (Enter / IME Search). Clear only clears text; it does not run search.
- `MauiProjectScanner` / `TalkDSLMvuEmitter` seed `#searchQuery` / `#searchResults` when `OnSearchBarButtonPressed` + `resultsLabel` are present.
- Live MVU diff: `TryPatchTextFieldInPlace` must unwrap Border→Grid SearchBar chrome (`FindMountedTextBox` / `HOST_PARITY: SearchBarTextFieldInPlacePatch`). Otherwise each keystroke replaces the TextBox and focus is lost.
