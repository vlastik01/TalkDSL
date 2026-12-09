# Migration gap — FlexLayout

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/FlexLayout.md`; Animations `EasingsPage` Wrap gallery
- **Message:** MAUI FlexLayout has no direct widget
- **Status:** Resolved (bundled TalkDSL catalog). Sibling FlexLayout_* share subject.

## Implemented Smalltalk

```smalltalk
"Wrap + flow (MAUI FlexLayout Wrap=\"Wrap\"):"
WrapStack new
    spacing: 8;
    add: (... children ...);
    yourself

"With FlexLayout.Basis=\"100%\" section headers, remigrate emits:"
VerticalStack new
    spacing: 8;
    add: (WrapStack new … built-in cards …; yourself);
    add: (Label new text: 'Custom easings'; …; yourself);
    add: (WrapStack new … custom cards …; yourself);
    yourself
```

## Host / emitter notes

- `TalkDSLMvuEmitter.EmitFlexLayout` → `WrapStack` when `Wrap="Wrap"`; else `HorizontalStack`.
- `FlexLayout.Basis="100%"` children become full-width breaks between WrapStack segments.
- Live / desktop: Avalonia `WrapPanel` (`ItemSpacing` / `LineSpacing` from `spacing:`).
