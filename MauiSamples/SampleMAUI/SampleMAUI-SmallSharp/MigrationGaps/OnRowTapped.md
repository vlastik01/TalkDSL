# Migration gap — OnRowTapped

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/TouchBehavior/TouchBehaviorCollectionViewMultipleSelectionViewModel.cs:14`
- **Message:** Unsupported `Trace.TraceInformation` statement.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

`CollectionView` row tap → `#onRowTapped` with creator name in `#status` / `#lastTappedName`.

```smalltalk
"In update:model:"
#onRowTapped -> [
    | name |
    name := (msg at: #value) asString.
    model
        at: #lastTappedName putImmutable: name;
        at: #status putImmutable: (name , ' Tapped')
].

"In view:dispatch:"
add: (ListView new
    items: (model at: #contentCreators);
    onSelect: [ :item | dispatch value: #{ #type -> #onRowTapped. #value -> item asString } ];
    yourself).
```

## Host / emitter notes

- Prefer row `onTap:` / `ListView` `onSelect:` over native Trace logging.
- Multiple selection: track `#selectedItems` as an immutable list; toggle on `#onRowTapped` and toast `Number of Creators Selected: N` (see `TouchBehaviorCollectionViewMultipleSelectionPageApp`).

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/OnRowTapped.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
