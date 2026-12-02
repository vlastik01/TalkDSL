# Migration gap — SelectedItemEventArgsConverter

- **Category:** `Other`
- **Source:** `SelectedItemEventArgsConverterPage` ListView + EventToCommandBehavior ItemSelected
- **Message:** Need onSelect with row value → handleItemSelected; clear selection after tap.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#handleItemSelected -> [
    | next text |
    text := (msg at: #value).
    next := (text == nil)
        ifTrue: [ model ]
        ifFalse: [
            (model at: #labelText putImmutable: (text asString , ' has been selected'))
                at: #itemSelected putImmutable: ''
        ]
].

add: (ListView new
    items: (model at: #stringItemSource);
    selectedItem: (model at: #itemSelected);
    onSelect: [ :item | dispatch value: #{ #type -> #handleItemSelected. #value -> item asString } ];
    yourself).
```

## Host / emitter notes

- Hoister maps `ItemSelected` → `onSelect:` (row value passed).
- Catalog `HandleItemSelected` / this subject fill the update branch.
