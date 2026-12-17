# Migration gap — Application ItemTemplate

- **Category:** `Other`
- **Source:** `ItemTemplate="{StaticResource AnimalTemplate}"` declared on `App.xaml`
- **Status:** Resolved
- **Message:** Application DataTemplates expand onto every page CollectionView.

## Implemented Smalltalk

`MauiControlTemplateHoister` merges `App.xaml` DataTemplates, then the page dictionary. The CollectionView emits templated `itemRows:` from that visual.

```smalltalk
^ items inject: (VerticalStack new spacing: 0; yourself) into: [ :col :item |
    col add: (self itemRow: item dispatch: dispatch)
]
```

## Host / emitter notes

- Page-local DataTemplate keys override the application key.
