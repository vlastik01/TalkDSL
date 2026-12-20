# Migration gap — FlyoutPage NamedColor

- **Category:** `Pages`
- **Source:** MAUI `FlyoutPageDemoPage` + `NamedColor` list (ControlGallery)
- **Message:** Flyout color picker — seed `mauiNamedColors`, select → swatch + RGB/HSL (`asFixed2`), Choose a color opens flyout.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `FlyoutPageNamedColor_*` share subject.

## Implemented Smalltalk

```smalltalk
"init — MAUI selects ItemsSource[0]; never reuse gallery #items"
items := '' mauiNamedColors.
first := items at: 1.
^ #{
    #namedColors -> items.
    #flyoutColorName -> (first at: #name).
    #flyoutColor -> (first at: #hex).
    #flyoutRed -> (first at: #red).
    #flyoutGreen -> (first at: #green).
    #flyoutBlue -> (first at: #blue).
    #flyoutHue -> (first at: #hue).
    #flyoutSaturation -> (first at: #saturation).
    #flyoutLuminosity -> (first at: #luminosity).
    #isFlyoutOpen -> false
}

#showFlyoutClicked -> [
    model at: #isFlyoutOpen putImmutable: true
].
#selectColor -> [
    | item next |
    item := msg at: #value.
    (item == nil) ifTrue: [ ^ model ].
    next := model at: #flyoutColorName putImmutable: (item at: #name).
    next := next at: #flyoutColor putImmutable: (item at: #hex).
    next := next at: #flyoutRed putImmutable: (item at: #red).
    next := next at: #flyoutGreen putImmutable: (item at: #green).
    next := next at: #flyoutBlue putImmutable: (item at: #blue).
    next := next at: #flyoutHue putImmutable: (item at: #hue).
    next := next at: #flyoutSaturation putImmutable: (item at: #saturation).
    next := next at: #flyoutLuminosity putImmutable: (item at: #luminosity).
    next at: #isFlyoutOpen putImmutable: false
].
```

Detail swatch: `backgroundColor: (model at: #flyoutColor)`. Labels: `('R = ', ((model at: #flyoutRed) asFixed2))` (same for Green/Blue/Hue/Saturation/Luminosity).

## Host / emitter notes

- Emitter detects `NamedColor` in FlyoutPage XAML → specialized init/view/helpers (`EmitNamedColorFlyout*`).
- Nested gallery hosts must seed `#namedColors` on navigate (ControlGallery `#openControl` → `seedFlyoutModel:`) — never bind the flyout list to shared `#items` (mauiAnimals).
- Interpreter / emitters: `mauiNamedColors`, `asFixed2` (MAUI `{0:F2}`).
- Do not emit literal `text: '{Binding Name}'` chrome for Title bindings.
