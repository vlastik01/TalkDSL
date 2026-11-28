# Migration gap — RatingView

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/RatingView.md`
- **Message:** MAUI RatingView placeholder
- **Status:** Resolved (bundled SmallSharp catalog). Sibling RatingView_* share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#setRating -> [
    model at: #rating putImmutable: (msg at: #value)
].
```

## Host / emitter notes

- Track #rating with #setRating from star taps.
