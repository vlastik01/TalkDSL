# Migration gap — FlexLayout

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/FlexLayout.md`; Animations `EasingsPage` Wrap gallery; ControlGallery `FlexLayoutDemoPage`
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

"Direction=Column with Order=-1 image + Grow spacer + Button (ControlGallery cards):"
DockPanel new
    fillHeight;
    add: (Button new dock: #bottom; text: 'Learn more'; …; yourself);
    add: (VerticalStack new
        spacing: 0;
        add: (Image new source: 'seatedmonkey.jpg'; width: 180; height: 180; alignment: #center; yourself);
        add: (Label new text: 'Seated Monkey'; …; yourself);
        … bullets …;
        yourself);
    yourself
```

## Host / emitter notes

- `TalkDSLMvuEmitter.EmitFlexLayout` → `WrapStack` when `Wrap="Wrap"`; `VerticalStack` / DockPanel when `Direction="Column"`; else `HorizontalStack`.
- `FlexLayout.Basis="100%"` children become full-width breaks between WrapStack segments.
- `FlexLayout.Order` sorts children (image `Order="-1"` paints above title).
- `FlexLayout.Grow` empty Label + trailing Button → `DockPanel` with `dock: #bottom` Learn more.
- `FlexLayout.AlignSelf="Center"` → `alignment: #center`.
- ScrollView `Orientation="Both"` → `orientation: #both` (Live enables horizontal + vertical bars).
- Live / desktop: Avalonia `WrapPanel` (`ItemSpacing` / `LineSpacing` from `spacing:`).
