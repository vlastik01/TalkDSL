# Migration gap — PickerColorItems

- **Category:** `Input`
- **Source:** MAUI `<Picker>` with inline `<Picker.Items><x:String>…` + `SelectedIndexChanged` painting a `BoxView`
- **Message:** Migrated as ColorsConverter (`mauiColorNames`) or an empty `items:` when the shell model lacked `#colorNames`; dropdown showed no colors.
- **Status:** Resolved (bundled TalkDSL catalog + Live host).

## Implemented Smalltalk

```smalltalk
#colorNames -> #('Aqua' 'Black' 'Blue' 'Fuchsia' 'Gray' 'Green' 'Lime' 'Maroon' 'Navy' 'Olive' 'Purple' 'Red' 'Silver' 'Teal' 'White' 'Yellow').
#selectedColor -> ''.
#backgroundColor -> '#000000'.

#selectColor -> [
    | next name hex |
    name := (msg at: #value) asString.
    hex := ((name colorConverterMetrics) at: #hex).
    next := model at: #selectedColor putImmutable: name.
    next at: #backgroundColor putImmutable: hex
].

Picker new
    title: 'Color';
    items: (model at: #colorNames);
    selectedItem: (model at: #selectedColor);
    onSelect: [ :item | dispatch value: #{ #type -> #selectColor. #value -> item asString } ];
    yourself
```

## Host / emitter notes

`MauiXamlParser` stores `Picker.Items` as a newline-separated `Items` attribute. `TalkDSLMvuEmitter` emits the literal `#('Aqua' …)` list and `#selectColor` → `colorConverterMetrics` hex for the painted box. Live `BuildPickerControl` accepts array literals and uses `title:` as ComboBox placeholder.
