# Migration gap — SizedCardZeroPadding

- **Category:** `Layout`
- **Source:** `Border` / Avatar `WidthRequest` + `HeightRequest` without `Padding`
- **Message:** Fixed-size avatar Cards inherited the default Card padding (16) and clipped initials.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
"Prefer an explicit zero pad on avatar circles."
^ Card new
    width: 44;
    height: 44;
    padding: 0;
    cornerRadius: 22;
    backgroundBrushStart: '#4521C2';
    backgroundBrushEnd: '#2563EB';
    borderThickness: 0;
    add: (Label new text: (item at: #initials) asString; alignment: #center; yourself);
    yourself
```

## Host / emitter notes

Live (and desktop Card hosts) default `padding` to **0** when both `width:` and `height:` are set and `padding:` is omitted. Unsized Cards still default to 16. Remigrate of MAUI `Avatar` styles should also emit `padding: 0`.
