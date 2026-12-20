# Migration gap — CollectionView GridItemsLayout Span

- **Category:** `Other`
- **Source:** MAUI `CollectionView` + `GridItemsLayout Span="2"` (ControlGallery animals)
- **Message:** Templated CollectionView remigrated as a single-column `VerticalStack` of cards.
- **Status:** Resolved (`MauiXamlParser` ItemsLayout + `TalkDSLMvuEmitter` + `inGroupsOf:`).

## Implemented Smalltalk

```smalltalk
"In init"
#items -> ('' mauiAnimals).

"In view:dispatch:"
add: (ScrollView new
    add: (self itemRows: (model at: #items) dispatch: dispatch);
    yourself).

"Helpers"
itemRows: items dispatch: dispatch [
    ^ (items inGroupsOf: 2) inject: (VerticalStack new spacing: 12; yourself) into: [ :col :pair |
        col add: (self itemPair: pair dispatch: dispatch)
    ]
].

itemPair: pair dispatch: dispatch [
    | grid |
    grid := Grid new columnWidths: '*,*'; spacing: 12; yourself.
    ^ (1 to: (pair size)) inject: grid into: [ :g :i |
        g add: ((self itemRow: (pair at: i) dispatch: dispatch) column: (i - 1); yourself)
    ]
].
```

## Host / emitter notes

- Parser stores `ItemsLayoutSpan` / vertical+horizontal item spacing from `<GridItemsLayout>`.
- Span > 1 → `inGroupsOf:` + `Grid` with `columnWidths: '*,*…'` and `spacing:` from HorizontalItemSpacing.
- Interpreter / C# / Swift / Kotlin: `inGroupsOf:`.
