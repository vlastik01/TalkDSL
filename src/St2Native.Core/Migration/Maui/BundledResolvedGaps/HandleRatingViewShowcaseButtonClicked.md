# Migration gap — HandleRatingViewShowcaseButtonClicked

- **Category:** `Other`
- **Source:** `RatingViewsPage` gallery navigation button
- **Message:** Sample-page drill-in button is not automatically wired in MVP.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `HandleRatingView*ButtonClicked` handlers share the same pattern.

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #status -> ''.
    #navigateTo -> ''
}.

"In update:model:"
#handleRatingViewShowcaseButtonClicked -> [
    | next |
    next := model at: #status putImmutable: 'Open RatingViewShowcase'.
    next at: #navigateTo putImmutable: 'RatingViewShowcase'
].
```

## Host / emitter notes

- Let the outer shell own actual page replacement; inner pages only announce intent via `#navigateTo`.
- The same shape works for XAML/C#/showcase sibling pages.
