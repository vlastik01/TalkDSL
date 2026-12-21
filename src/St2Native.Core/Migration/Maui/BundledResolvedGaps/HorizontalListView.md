# Migration gap — HorizontalListView

- **Category:** `Other`
- **Source:** Sharpnado `HorizontalListView` (horizontal gallery strip)
- **Message:** MAUI control `<HorizontalListView>` does not have a direct built-in TalkDSL widget.
- **Status:** Resolved (bundled TalkDSL catalog + `KnownControlAliases`). Sibling `HorizontalListView_*` gaps share subject.

## Implemented Smalltalk

Sharpnado `HorizontalListView` is a horizontal `CollectionView`. Remigrate stamps `ItemsLayoutOrientation=Horizontal` and emits a horizontal `ScrollView` of item cards.

```smalltalk
add: (ScrollView new
    orientation: #horizontal;
    add: (self itemRows: (model at: #galleryPhotos) dispatch: dispatch);
    yourself).
```

## Host / emitter notes

- Alias `HorizontalListView` → `CollectionView` in `MauiProjectScanner.KnownControlAliases`.
