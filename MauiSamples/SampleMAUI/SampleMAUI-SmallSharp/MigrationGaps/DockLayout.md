# Migration gap — DockLayout

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Layouts/DockLayoutPage.xaml:16`
- **Message:** MAUI control <DockLayout> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `DockLayoutPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

Compose docked regions with nested `VerticalStack` / `Card` (top band + fill).

```smalltalk
"In update:model:"
#todoGap -> [ model ].

"In view:dispatch: (replaces placeholder Label)"
add: (VerticalStack new
    spacing: 4;
    add: (Label new text: 'Top'; backgroundColor: '#E3F2FD'; padding: 8; yourself);
    add: (Card new
        padding: 12;
        add: (Label new text: 'Fill'; alignment: #center; yourself);
        yourself);
    yourself);
```

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/DockLayout.md`).
