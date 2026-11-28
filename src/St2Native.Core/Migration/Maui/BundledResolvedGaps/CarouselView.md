# Migration gap — CarouselView

- **Category:** `Other`
- **Source:** MAUI `CarouselView` / ItemsSource pages
- **Message:** No first-class carousel pager in MVP; was a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog + `SmallSharpMvuEmitter` ListView mapping). Sibling `CarouselView_*` gaps share subject.

## Implemented Smalltalk

MAUI `CarouselView` → `ListView` with `#itemSource` / `#selectedItem` and `#selectCarouselItem`. Peek/snap approximated; rich ItemTemplates become string rows.

```smalltalk
"In update:model:"
#todoGap -> [ model ].
#selectCarouselItem -> [
    | next |
    next := model at: #selectedItem putImmutable: (msg at: #value) asString.
    next at: #status putImmutable: ('Selected ' , (msg at: #value) asString)
].

"In view:dispatch:"
add: (ListView new
    items: (model at: #itemSource);
    selectedItem: (model at: #selectedItem);
    spacing: 8;
    onSelect: [ :item | dispatch value: #{ #type -> #selectCarouselItem. #value -> item asString } ];
    yourself);
```

## Host / emitter notes

- Prefer `ListView` over a custom carousel / Platforms/*.st.
- Optional later: horizontal pager host; keep selection in MVU.
