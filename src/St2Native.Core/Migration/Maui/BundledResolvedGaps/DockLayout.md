# Migration gap — DockLayout

- **Category:** `Other`
- **Source:** MAUI `<DockLayout>`
- **Message:** MAUI control <DockLayout> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

There is no first-class `DockLayout` widget yet. Approximate MAUI
`DockPosition` Top/Bottom/Left/Right/Center with nested `VerticalStack` /
`HorizontalStack` and stretch `Button` chips (see sample `DockLayoutPageApp`).

```smalltalk
"In view:dispatch: — simple Top / Left-Center-Right / Bottom frame"
add: (Card new
    height: 400;
    padding: 16;
    backgroundColor: '#F5F5F5';
    add: (VerticalStack new
        spacing: 10;
        add: (Button new text: 'Top'; height: 50; backgroundColor: '#512BD4'; foregroundColor: '#FFFFFF'; yourself);
        add: (HorizontalStack new
            spacing: 15;
            add: (Button new text: 'Left'; width: 80; height: 180; backgroundColor: '#512BD4'; foregroundColor: '#FFFFFF'; yourself);
            add: (Button new text: 'Center'; height: 180; backgroundColor: '#512BD4'; foregroundColor: '#FFFFFF'; yourself);
            add: (Button new text: 'Right'; width: 90; height: 180; backgroundColor: '#512BD4'; foregroundColor: '#FFFFFF'; yourself);
            yourself);
        add: (Button new text: 'Bottom'; height: 70; backgroundColor: '#512BD4'; foregroundColor: '#FFFFFF'; yourself);
        yourself);
    yourself);
```

## Host / emitter notes

- Prefer declarative MVU in `DockLayoutPageApp` over Platforms/*.st.
- Emitter maps `<DockLayout>` → `VerticalStack` stand-in; hand-compose regions for demos.
- Catalog symbol: `#todoGap` (also ` #todoGap` when subject matches).
