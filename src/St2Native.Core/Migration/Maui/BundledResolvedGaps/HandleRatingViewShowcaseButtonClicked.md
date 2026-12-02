# Migration gap — HandleRatingViewShowcaseButtonClicked

- **Category:** `Other`
- **Source:** `RatingViewsPage` navigation buttons
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#handleRatingViewShowcaseButtonClicked -> [
    | next |
    next := model at: #status putImmutable: 'Open RatingViewShowcase'.
    next at: #navigateTo putImmutable: 'RatingViewShowcase'
].
#handleRatingViewXamlButtonClicked -> [
    | next |
    next := model at: #status putImmutable: 'Open RatingViewXaml'.
    next at: #navigateTo putImmutable: 'RatingViewXaml'
].
#handleRatingViewCsharpButtonClicked -> [
    | next |
    next := model at: #status putImmutable: 'Open RatingViewXaml'.
    next at: #navigateTo putImmutable: 'RatingViewXaml'
].
```
