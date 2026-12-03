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

"Gradient fill (AvatarViewColors last sample):"
AvatarView new
    text: 'ZS';
    textColor: 'Black';
    backgroundBrushStart: 'Gold';
    backgroundBrushEnd: 'Red';
    borderColor: 'Yellow';
    borderWidth: 1;
    width: 48;
    height: 48;
    cornerRadius: 24;
    yourself.
```

## Host / emitter notes

- Emit `<AvatarView>` as `AvatarView`, not `Card`/`Label`.
- Props: `text:`, `textColor:`, `backgroundColor:`, `backgroundBrushStart:`/`backgroundBrushEnd:`, `borderWidth:`, `borderColor:`, `borderBrushStart:`/`borderBrushEnd:`, `source:`/`imageSource:`, `cornerRadius:`, size.
- Live `BuildAvatarViewControl` and desktop emitter share the same chrome (solid/gradient stroke and fill). Never parent the same content twice.
- Corner badges: wrap `AvatarView` + badge in sized `Overlay` (`width:`/`height:`) so Live stacks them in one cell (MAUI Grid).
- Pending/missing `source:` falls back to initials text (no wrap) until the bitmap resolves.
- Keyboard sample: red padded container + `AvatarView` keys (`text: '1'`…, `#80AA0000` / `#30AA0000` fills, white stroke). Never emit Card `"Avatar"` stubs.
- Style `BasedOn`: derived setters override base (e.g. `KeyboardKeyNumber` `#80AA0000` wins over `AvatarViewSamplesBase` Black). Inline XAML attrs still win over all Style layers.
- Flattened `Grid` keeps `backgroundColor:` from Style/`BackgroundColor` (SampleKeyboard Red panel).
- Rating sample: `strokeShape: 'Polyline …'` clips to a star; `clipWidth:` half-star; `source:` for image stars. Gold→Red via `backgroundBrushStart:`/`End:`.
- Shadows sample: `shadowColor:` / `shadowOpacity:` / `shadowRadius:` / `shadowOffset:` + optional `rotation:`. Text `ZS` (no ImageSource on the MAUI page).
- Shapes sample: asymmetric `cornerRadius: 'tl,tr,br,bl'` (+ `rotation: 45` pointer). Avalonia clamps negative MAUI exotic radii to ≥ 0.
- Sizes sample: 16/32/64/128 with `fontSize:` / `italic:` / `bold:` — never Card `"Avatar"` stubs.
