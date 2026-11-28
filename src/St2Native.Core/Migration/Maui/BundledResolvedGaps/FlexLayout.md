# Migration gap — FlexLayout

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/FlexLayout.md`
- **Message:** MAUI FlexLayout has no direct widget
- **Status:** Resolved (bundled SmallSharp catalog). Sibling FlexLayout_* share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
"In view:dispatch: replace FlexLayout with:"
HorizontalStack new
    spacing: 8;
    add: (... children ...);
    yourself
```

## Host / emitter notes

- Compose HorizontalStack/VerticalStack; no Platforms/*.st.
