# Migration gap — CardViewExpander

- **Category:** `Other`
- **Source:** MAUI `CardViewExpander` with a page `ControlTemplate`
- **Status:** Resolved
- **Message:** Expander cards expand the ControlTemplate and hide when tapped.

## Implemented Smalltalk

`MauiControlTemplateHoister` treats `CardViewExpander` like `CardView`. The page code-behind sets `IsVisible = false` on tap, so each card gets a `#cardVisibleN` flag and `#hideCardVisibleN`.

```smalltalk
#hideCardVisible1 -> [
    model at: #cardVisible1 putImmutable: false
]
```

## Host / emitter notes

- `Expander` emits as `Grid`.
- `visible:` follows the card flag. A tap hides the card.
- `FontImageSource` glyphs become MaterialIcons labels.
