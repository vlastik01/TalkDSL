# Migration gap — HslColorSelector

- **Category:** `Other`
- **Source:** MAUI `HslColorViewModel` color selector (`Simple` / `Better` / `Compiled` / `Mixed`)
- **Message:** BindingContext `Color="Sienna"` plus TwoWay Hue/Saturation/Luminosity sliders.
- **Status:** Resolved (bundled TalkDSL catalog + `TalkDSLMvuEmitter` color-selector seeds/setters).

## Implemented Smalltalk

`ContentPage.BindingContext` `Color="Sienna"` seeds hex, nearest name, and MAUI 0..1 HSL. Dragging a slider rebuilds the swatch through `Color.FromHsla` and `NamedColor.GetNearestColorName`.

```smalltalk
"In init"
#color -> '#A0522D'.
#name -> 'Sienna'.
#hue -> 0.053623188.
#saturation -> 0.5609756.
#luminosity -> 0.4019608.

"In update:model:"
#setHue -> [
    | next color |
    color := ('' hexFromHsl: (msg at: #value) saturation: (model at: #saturation) luminosity: (model at: #luminosity)).
    next := model at: #hue putImmutable: (color hslHue).
    next := next at: #saturation putImmutable: (color hslSaturation).
    next := next at: #luminosity putImmutable: (color hslLuminosity).
    next := next at: #color putImmutable: color.
    next at: #name putImmutable: (color nearestColorName)
].
#setSaturation -> [
    | next color |
    color := ('' hexFromHsl: (model at: #hue) saturation: (msg at: #value) luminosity: (model at: #luminosity)).
    next := model at: #hue putImmutable: (color hslHue).
    next := next at: #saturation putImmutable: (color hslSaturation).
    next := next at: #luminosity putImmutable: (color hslLuminosity).
    next := next at: #color putImmutable: color.
    next at: #name putImmutable: (color nearestColorName)
].
#setLuminosity -> [
    | next color |
    color := ('' hexFromHsl: (model at: #hue) saturation: (model at: #saturation) luminosity: (msg at: #value)).
    next := model at: #hue putImmutable: (color hslHue).
    next := next at: #saturation putImmutable: (color hslSaturation).
    next := next at: #luminosity putImmutable: (color hslLuminosity).
    next := next at: #color putImmutable: color.
    next at: #name putImmutable: (color nearestColorName)
].

"In view:dispatch:"
add: (Card new
    backgroundColor: (model at: #color);
    height: 160;
    cornerRadius: 16;
    yourself).
```

## Host / emitter notes

- Bound `BoxView Color="{Binding Color}"` emits a filled `Card`, not a Spacer.
- Implicit Slider `MinimumTrackColor` / `ThumbColor` expand to `foregroundColor:` (`Light=#512BD4`). `MaximumTrackColor` expands to `backgroundColor:` (`Light=#948EA8`).
- Push/pop reseeds the destination page from `ShellSeedDefaults`.
- Hue is MAUI `Color.GetHue()` in 0..1 (`Hue = 0.05` for Sienna).
