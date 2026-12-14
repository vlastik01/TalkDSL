# Migration gap — BorderAsymmetricCorner

- **Status:** Resolved
- **Category:** `Layout`
- **Summary:** MAUI `<Border>` with `StrokeShape` `RoundRectangle CornerRadius="40,0,0,40"` and `HorizontalOptions="Center"` emits a content-sized `Card` with asymmetric `cornerRadius:` and `alignment: #center`. Live/desktop honor child alignment inside a DemoSurface `Card` instead of stretching to fill.

## Implemented Smalltalk

```smalltalk
#borderDemo -> [
  "Emitter + Live: asymmetric cornerRadius string + alignment: #center on Card."
  ^ model
]
```

## Host / emitter notes

- `TalkDSLMvuEmitter` keeps the full `CornerRadius` string when it contains commas (`cornerRadius: '40,0,0,40'`).
- `HorizontalOptions` / `VerticalOptions` → `alignment:` / `verticalAlignment:`.
- Live + desktop `Card`: single child with `alignment:` packs instead of Stretch; `ParseCornerRadiusProp` / `ParseDesktopCornerRadius` apply TL,TR,BR,BL.
- Android `Card` wraps width when `alignment:` is center/end/start.
