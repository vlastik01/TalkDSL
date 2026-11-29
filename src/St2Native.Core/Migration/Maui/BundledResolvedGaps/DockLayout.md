# Migration gap — DockLayout

- **Category:** `Other`
- **Source:** MAUI `<DockLayout>`
- **Message:** MAUI control <DockLayout> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Use built-in `DockPanel` with `dock: #top/#bottom/#left/#right` on children.
Add the fill/center child **last** (no `dock:`, or `dock: #fill`).

```smalltalk
add: (DockPanel new
    lastChildFill: true;
    height: 400;
    add: (Button new text: 'Top'; dock: #top; height: 50; backgroundColor: '#512BD4'; foregroundColor: '#FFFFFF'; yourself);
    add: (Button new text: 'Bottom'; dock: #bottom; height: 70; backgroundColor: '#512BD4'; foregroundColor: '#FFFFFF'; yourself);
    add: (Button new text: 'Left'; dock: #left; width: 80; backgroundColor: '#512BD4'; foregroundColor: '#FFFFFF'; yourself);
    add: (Button new text: 'Right'; dock: #right; width: 90; backgroundColor: '#512BD4'; foregroundColor: '#FFFFFF'; yourself);
    add: (Button new text: 'Center'; backgroundColor: '#512BD4'; foregroundColor: '#FFFFFF'; yourself);
    yourself);
```

## Host / emitter notes

- Live / C# Desktop hosts map `DockPanel` → Avalonia `DockPanel`.
- `lastChildFill: false` matches MAUI `ShouldExpandLastChild=false`.
- See sample `DockLayoutPageApp`.
- Catalog symbol: `#todoGap` (also ` #todoGap` when subject matches).
