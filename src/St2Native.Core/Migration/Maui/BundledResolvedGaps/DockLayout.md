# Migration gap — DockLayout

- **Category:** `Other`
- **Source:** MAUI `<DockLayout>`
- **Message:** MAUI control <DockLayout> does not have a direct built-in TalkDSL widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled TalkDSL catalog).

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
- Left/Right children **stretch vertically** to the remaining band (same height as Center). Use `alignment: #center` only when a docked side child should stay mid-height (form labels).
- Horizontal/vertical spacing props map to child margins so chips do not fuse.
- See sample `DockLayoutPageApp`.
- Catalog symbol: `#todoGap` (also ` #todoGap` when subject matches).
