# Migration gap — ContentView as page root

- **Category:** `Other`
- **Source:** `CatDetailPage` whose content is `<controls:AnimalDetailView />`
- **Status:** Resolved
- **Message:** A ContentView used as the page root expands to its XAML visual.

## Implemented Smalltalk

`MauiControlTemplateHoister` expands a root ContentView before walking children. Bindings on the view become page model fields.

```smalltalk
Label new text: ((model at: #name) asString); yourself
```

## Host / emitter notes

- Nested ContentViews were already expanded. This covers the page-root case that previously emitted `[Unsupported MAUI control: AnimalDetailView]`.
