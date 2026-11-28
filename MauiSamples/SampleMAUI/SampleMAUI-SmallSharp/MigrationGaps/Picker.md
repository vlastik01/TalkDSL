# Migration gap — Picker

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/CharactersValidationBehaviorPage.xaml:42`
- **Message:** No Picker widget in MVP; placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `Picker_*` gaps share subject.

## Implemented Smalltalk

MAUI `Picker` → `ListView` with `#items` / `#selectedItem` and `#selectPickerItem` (same pattern as `CarouselView` / character type picker).

```smalltalk
"In init:"
^ #{ #pickerItems -> #( 'Any' 'Digit' 'Letter' ). #selectedItem -> 'Any' }.

"In update:model:"
#selectPickerItem -> [
    model
        at: #selectedItem putImmutable: (msg at: #value) asString;
        at: #status putImmutable: ('Selected ' , (msg at: #value) asString)
].

"In view:dispatch:"
add: (ListView new
    items: (model at: #pickerItems);
    selectedItem: (model at: #selectedItem);
    spacing: 4;
    onSelect: [ :item | dispatch value: #{ #type -> #selectPickerItem. #value -> item asString } ];
    yourself).
```

## Host / emitter notes

- Prefer `ListView` over Platforms/*.st dropdown.
- Enum pickers: seed string labels in `init`; bind labels in view for read-only display.

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/Picker.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
