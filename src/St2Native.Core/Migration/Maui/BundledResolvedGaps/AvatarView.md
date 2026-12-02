# Migration gap — AvatarView

- **Category:** `Other`
- **Source:** MAUI `AvatarView` / Gravatar pages
- **Message:** No first-class AvatarView widget in MVP; was a placeholder Label / Card stand-in.
- **Status:** Resolved (bundled SmallSharp catalog + `AvatarView` host widget). Sibling `AvatarView_*` gaps share subject.

## Implemented Smalltalk

```smalltalk
add: (AvatarView new
    source: (((model at: #email) asString) gravatarUrlDefault: ((model at: #defaultGravatarSelected) asString));
    width: 128;
    height: 128;
    cornerRadius: '32,0,0,32';
    borderWidth: 2;
    borderBrushStart: 'Blue';
    borderBrushEnd: 'Red';
    yourself).

add: (AvatarView new
    text: 'SW';
    textColor: 'Yellow';
    backgroundColor: 'Green';
    borderWidth: 3;
    width: 48;
    height: 64;
    cornerRadius: '16,16,0,0';
    borderColor: 'Pink';
    bold: true;
    yourself).
```

## Host / emitter notes

- Live / desktop: clipped image **or** initials `text:` when source empty; solid `borderColor:` or vertical `borderBrushStart:`/`borderBrushEnd:` gradient.
- Emitter maps MAUI `AvatarView` → TalkDSL `AvatarView` (Text/TextColor/FontSize/FontAttributes + multi-corner `CornerRadius`, Stroke).
- Do not compose as Card + Label; do not add Platforms/*.st for avatar chrome.
