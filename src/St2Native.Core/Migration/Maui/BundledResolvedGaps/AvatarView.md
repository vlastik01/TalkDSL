# Migration gap — AvatarView

- **Category:** `Views`
- **Source:** CommunityToolkit `AvatarView` samples (Borders, BindableProperties, Gravatar, …)
- **Status:** Resolved — first-class TalkDSL `AvatarView` (Live + desktop emitter). Do **not** emit Card placeholders.

## Implemented Smalltalk

```smalltalk
AvatarView new
    text: 'ZS';
    textColor: 'White';
    backgroundColor: 'Black';
    borderWidth: 1;
    borderColor: 'Red';
    width: 64;
    height: 64;
    cornerRadius: 32;
    yourself.

"Gradient stroke (AvatarViewBorders last sample / Gravatar):"
AvatarView new
    text: 'ZS';
    textColor: 'White';
    backgroundColor: 'Black';
    borderWidth: 3;
    borderBrushStart: 'Blue';
    borderBrushEnd: 'Red';
    width: 64;
    height: 64;
    cornerRadius: 32;
    yourself.
```

## Host / emitter notes

- Emit `<AvatarView>` as `AvatarView`, not `Card`/`Label`.
- Props: `text:`, `textColor:`, `backgroundColor:`, `borderWidth:`, `borderColor:`, `borderBrushStart:`/`borderBrushEnd:`, `source:`/`imageSource:`, `cornerRadius:`, size.
- Live `BuildAvatarViewControl` and desktop emitter share the same chrome (solid border vs gradient ring). Never parent the same content twice.
