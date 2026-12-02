# Migration gap — SetRed

- **Category:** `Other`
- **Source:** `NavigationBarPage` RGB sliders
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#setRed -> [
    | next |
    next := model at: #redSliderValue putImmutable: (msg at: #value) asNumber asInteger.
    next at: #status putImmutable: ('Red ' , (msg at: #value) asString)
].

#setGreen -> [
    | next |
    next := model at: #greenSliderValue putImmutable: (msg at: #value) asNumber asInteger.
    next at: #status putImmutable: ('Green ' , (msg at: #value) asString)
].

#setBlue -> [
    | next |
    next := model at: #blueSliderValue putImmutable: (msg at: #value) asNumber asInteger.
    next at: #status putImmutable: ('Blue ' , (msg at: #value) asString)
].

#setStyle -> [
    | next style |
    style := (msg at: #value) asString.
    next := model at: #navigationBarStyle putImmutable: style.
    next at: #status putImmutable: ('Style: ' , style)
].
```

## Host / emitter notes

- Live previews `#RRGGBB` from the three slider channels.
