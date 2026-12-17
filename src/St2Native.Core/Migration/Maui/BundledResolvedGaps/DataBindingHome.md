# Migration gap — DataBinding gallery home

- **Category:** `Navigation`
- **Source:** MAUI `DemoCatalog` + grouped `CollectionView` home (`Groups`, `FilterOptions`, `SearchBar`)
- **Status:** Resolved
- **Message:** Home gallery seeds DemoCatalog rows and filters them.

## Implemented Smalltalk

Pages whose code-behind reads `DemoCatalog` inherit the catalog `new("Title", "Desc", MaterialIcons.Glyph, typeof(Page), category)` rows. The grouped list, chips, search, and card tap remigrate as:

```smalltalk
#searchDemos -> [
    | next |
    next := model at: #searchText putImmutable: (((msg at: #value) asString) trim).
    self applyDemoFilter: next
].

#selectDemoFilter -> [
    | next |
    next := model at: #selectedFilter putImmutable: ((msg at: #value) asString).
    self applyDemoFilter: next
].
```

## Host / emitter notes

- `LinearItemsLayout Orientation="Horizontal"` emits `ScrollView orientation: #horizontal` and a chip row.
- Cards dispatch `#pushPage` with the demo page key.
- Search matches title, description, and page type name, ignoring case.
- Empty filter results show the MAUI empty view (`No demos found`).
