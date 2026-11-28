# Migration gap — Path

- **Category:** `Other`
- **Source:** MAUI `Path` (SVG geometry beside AvatarView fallbacks)
- **Message:** No first-class Path widget in MVP; was a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `Path_*` share subject.

## Implemented Smalltalk

MAUI `Path` icon chrome → small rounded `Card` + glyph `Label` until vector paths exist.

```smalltalk
"In view:dispatch: (replaces [Unsupported MAUI control: Path])"
add: (Card new
    width: 24;
    height: 24;
    cornerRadius: 12;
    backgroundColor: '#E3F2FD';
    padding: 4;
    add: (Label new text: '◎'; alignment: #center; fontSize: 12; color: '#1565C0'; yourself);
    yourself).
```

## Host / emitter notes

- Prefer declarative `Card` chrome over Skia/shape interop for sample pages.
- Pair with bundled `AvatarView.md` when Path decorates avatars.