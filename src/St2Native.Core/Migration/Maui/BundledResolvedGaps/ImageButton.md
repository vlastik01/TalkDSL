# Migration gap — ImageButton

- **Category:** `Other`
- **Source:** MAUI `ImageButton` (Icon, tint, source bindings)
- **Message:** No first-class `ImageButton` in MVP; placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). See also `ChangeColor.md` for tint cycle. Sibling `ImageButton_*` share subject.

## Implemented Smalltalk

```smalltalk
"In view:dispatch:"
add: (Button new
    text: (model at: #toggleableImageSource) asString;
    padding: 10;
    cornerRadius: 8;
    backgroundColor: '#1976D2';
    foregroundColor: '#FFFFFF';
    onTap: [ dispatch value: #toggleImageButton ];
    yourself).
```

## Host / emitter notes

- Prefer `Button` + `Image` sibling or `text:` showing asset name over Platforms/*.st.
- Tint: declarative `backgroundColor:` on Button (`ChangeColor` catalog).