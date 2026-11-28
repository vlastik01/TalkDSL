# Migration gap — AvatarView

- **Category:** `Other`
- **Source:** MAUI `AvatarView` / Gravatar pages
- **Message:** No first-class AvatarView widget in MVP; was a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog + `SmallSharpMvuEmitter` Card composition). Sibling `AvatarView_*` gaps share subject.

## Implemented Smalltalk

MAUI `AvatarView` (size, `CornerRadius`, border/`Stroke`) → sized `Card` + caption `Label` until Image/Gravatar source is wired. Emitter now emits this composition automatically; this entry demotes remaining AvatarView gaps and documents the pattern for hand fixes.

```smalltalk
"In update:model:"
#todoGap -> [ model ].

"In view:dispatch: (replaces placeholder Label)"
add: (Card new
    width: 128;
    height: 128;
    cornerRadius: 32;
    borderColor: '#2196F3';
    backgroundColor: '#E3F2FD';
    padding: 8;
    add: (VerticalStack new
        spacing: 4;
        add: (Label new text: 'Avatar'; alignment: #center; fontSize: 14; bold; color: '#1565C0'; yourself);
        add: (Label new text: (model at: #email) asString; alignment: #center; fontSize: 10; color: '#1C1C1E'; yourself);
        yourself);
    yourself);
```

## Host / emitter notes

- Prefer `Card` / `Image` + `cornerRadius:` / `borderColor:` over a custom AvatarView widget.
- Do not add Platforms/*.st for avatar chrome.
