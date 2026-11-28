# Migration gap — UniformItemsLayout

- **Category:** `Other`
- **Source:** MAUI `UniformItemsLayout` layout page
- **Message:** No first-class uniform grid widget; placeholder Label emitted.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `UniformItemsLayout_*` share subject.

## Implemented Smalltalk

Uniform grid → nested `HorizontalStack` rows of equal-size `Card` cells (`UniformItemsLayoutPageApp`).

```smalltalk
"In init"
#items -> #('A' 'B' 'C' 'D').
#maxColumns -> 2.

"In update:model:"
#addItem -> [
    model at: #items putImmutable: ((model at: #items) addImmutable: ('Box ', ((model at: #items) size) asString))
].

"In view:dispatch: — 2-column row helper"
add: (HorizontalStack new spacing: 4; alignment: #stretch;
    add: (Card new width: 80; height: 80; backgroundColor: '#1976D2';
        add: (Label new text: '1'; alignment: #center; color: '#FFFFFF'; yourself);
        yourself);
    add: (Card new width: 80; height: 80; backgroundColor: '#1976D2';
        add: (Label new text: '2'; alignment: #center; color: '#FFFFFF'; yourself);
        yourself);
    yourself);
```

## Host / emitter notes

- Use `ListView` + row template only when item count is dynamic; fixed demos use stacked `HorizontalStack` rows.
- `MaxColumns` / `MaxRows` → chunk `#items` in `view:dispatch:` or precompute `#rows` in `update:model:`.