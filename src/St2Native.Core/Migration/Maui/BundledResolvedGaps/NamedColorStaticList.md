# Migration gap — NamedColorStaticList

- **Category:** `Other`
- **Source:** MAUI `ItemsSource="{x:Static local:NamedColor.All}"`
- **Message:** The compiled color list stayed empty and selection did not fill the preview.
- **Status:** Resolved (bundled TalkDSL catalog + `mauiNamedColorCatalog`).

## Implemented Smalltalk

`NamedColor.All` seeds the full MAUI `Colors` list. Each row has `#friendlyName` and `#color`. Selecting a row copies `#color` into the preview.

```smalltalk
"In init"
#items -> '' mauiNamedColorCatalog.
#color -> ''.

"In update:model:"
#collectionViewSelectionChanged -> [
    | next item |
    item := msg at: #value.
    next := model at: #color putImmutable: (((item at: #color) ifNil: [ (item at: #hex) ]) asString).
    next
].

"In view:dispatch:"
text: (item at: #friendlyName) asString.
backgroundColor: (model at: #color).
```

- Interpreter: `mauiNamedColorCatalog`. The short Flyout list stays `mauiNamedColors`.
