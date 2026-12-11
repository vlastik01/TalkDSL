# Migration gap — Path

- **Category:** `Other`
- **Source:** MAUI `Path` (SVG geometry beside AvatarView fallbacks)
- **Message:** No first-class Path widget in MVP; was a placeholder Label.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `Path_*` share subject.

## Implemented Smalltalk

MAUI `Path` is a TalkDSL `Path`. A fill with no width stretches (torn check edge). A stroke with a width draws a curve.

```smalltalk
add: (Path new
    data: 'M0,0 L240,0 L235,10 L230,0 Z';
    fill: '{AppThemeBinding Light=#FFFDF6, Dark=#2E2B26}';
    strokeThickness: 0;
    height: 10;
    alignment: #stretch;
    yourself).
```

## Host / emitter notes

- Live and the desktop emitter paint `fill:` with Stretch Fill when width is unset.
- Android draws the same markup with Compose `PathParser`, scaled to the row.
- A stroked curve still uses `stroke:` and an explicit `width:`.