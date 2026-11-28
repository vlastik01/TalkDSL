# Migration gap — UniformItemsLayout

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Layouts/UniformItemsLayoutPage.xaml:20`
- **Message:** MAUI control <UniformItemsLayout> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/UniformItemsLayout.md`; apply in Shared `CommunityToolkitMauiSample.st` — `UniformItemsLayoutPageApp` (uniform `Card` grid)). Sibling `UniformItemsLayout_*` gaps share subject.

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

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/UniformItemsLayout.md` when remigrating other projects.
