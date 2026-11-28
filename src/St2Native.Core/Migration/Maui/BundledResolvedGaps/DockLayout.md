# Migration gap — DockLayout

- **Category:** `Other`
- **Source:** MAUI `<DockLayout>`
- **Message:** MAUI control <DockLayout> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog).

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

- Prefer declarative MVU in `DockLayoutPageApp` over Platforms/*.st.
- Catalog symbol: `#todoGap` (also ` #todoGap` when subject matches).
