# Migration gap — IconTintColorBehavior

- **Category:** `Behavior`
- **Source:** MAUI `IconTintColorBehavior` on `Image` / `ImageButton`
- **Message:** Hoisted to declarative `tintColor:` (no stub).
- **Status:** Resolved — Live host renders `Image` assets + `tintColor:`; sample uses declarative MVU.

## Implemented Smalltalk

`MauiInteractionHoister` copies `IconTintColorBehavior.TintColor` onto the host as `tintColor:`; `TalkDSLMvuEmitter` emits the cascade on `Image` / `Button` (ImageButton).

```smalltalk
Image new source: 'shield.png'; width: 56; height: 56; tintColor: '#FF0000'; yourself.
Image new source: src; tintColor: tint; onTap: [ dispatch value: #toggleImageButton ]; yourself.
Button new text: 'Button with Image'; imageSource: url; tintColor: btnTint; yourself.
```

Assets live under project `Assets/` (`shield.png`, `dotnet_bot.png`) and are listed in `#assets`.

## Host / emitter notes

- Live Avalonia resolves `Assets/`, `Resources/Images/`, then http(s) (cached). Remote SVG skipped (MAUI Mac parity).
- `tintColor:` uses OpacityMask fill (monochrome icon tint).
- MAUI `ColumnDefinitions="*, *, *"` icon rows remigrate to `DockPanel equalChildren: true` (not a left-packed `HorizontalStack`).
- Remigrate contract: Shared must contain `tintColor:` (hoister+emitter), not a hollow `#behavior_IconTintColorBehavior`.
