# Migration gap — IndexToArrayItemConverter

- **Category:** `Other`
- **Source:** `IndexToArrayItemConverterPage` Stepper + CollectionView via `IndexToArrayItemConverter`
- **Message:** Hollow stepper buttons / empty ListView; no index↔item sync.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init"
#selectedIndex -> 0.
#stringArray -> #( 'Value 0' 'Value 1' 'Value 2' 'Value 3' 'Value 4' 'Value 5' 'Value 6' 'Value 7' ).

"In update:model:"
#setSelectedIndex -> [
    model at: #selectedIndex putImmutable: (msg at: #value) asNumber
].
#selectArrayItem -> [
    | idx |
    idx := ((msg at: #value) asString) arrayItemIndexIn: (model at: #stringArray).
    model at: #selectedIndex putImmutable: idx
].

"In view:dispatch:"
add: (Stepper new value: idx; min: 0; max: 7; increment: 1;
    onChange: [ :val | dispatch value: #{ #type -> #setSelectedIndex. #value -> val } ]; yourself).
add: (ListView new
    items: items;
    selectedItem: (idx indexToArrayItem: items);
    onSelect: [ :item | dispatch value: #{ #type -> #selectArrayItem. #value -> item asString } ];
    yourself).
```

## Host / emitter notes

- Interpreter: `indexToArrayItem:`, `arrayItemIndexIn:`.
- Emitter: CollectionView + `IndexToArrayItemConverter` → ListView with StringArray seed + selectArrayItem.
