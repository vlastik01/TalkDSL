# Migration gap — StatusBarBehavior

- **Category:** `Behavior`
- **Source:** MAUI `StatusBarBehavior` on `Page` (StatusBarColor / StatusBarStyle bindings)
- **Message:** Platform status bar APIs (Android / iOS). No-op on Mac Catalyst, Windows, and Live Avalonia desktop (same note as the Toolkit sample).
- **Status:** Resolved — UI remigrates via first-class `Slider` / `Stepper` / labeled `Switch` (RadioButton); desktop shows an RGBA preview strip.

## Implemented Smalltalk

```smalltalk
#behavior_StatusBarBehavior -> [
    model at: #status putImmutable: 'StatusBarBehavior (Android/iOS only; desktop preview via Slider RGBA)'
].

#setRedSliderValue -> [ model at: #redSliderValue putImmutable: (msg at: #value) ].
#setGreenSliderValue -> [ model at: #greenSliderValue putImmutable: (msg at: #value) ].
#setBlueSliderValue -> [ model at: #blueSliderValue putImmutable: (msg at: #value) ].
#setAlphaSliderValue -> [ model at: #alphaSliderValue putImmutable: (msg at: #value) ].
```

Sample view uses:

```smalltalk
Slider new value: (model at: #redSliderValue); min: 0; max: 1; foregroundColor: '#FF0000';
    onChange: [ :val | dispatch value: #{ #type -> #setRedSliderValue. #value -> val } ]; yourself.
Stepper new value: (model at: #alphaSliderValue); min: 0; max: 1; increment: 0.1;
    onChange: [ :val | dispatch value: #{ #type -> #setAlphaSliderValue. #value -> val } ]; yourself.
'' rgbaHexR: r g: g b: b a: a.  "preview #AARRGGBB"
```

Modal button caption (set in MAUI code-behind): `Try StatusBarBehavior on Modal Page` — hand-tune or Overlay modal on Live.

## Host / emitter notes

- `Slider` / `Stepper` are first-class TalkDSL widgets (hoister/emitter + Live/desktop host).
- `RadioButton` → `Switch` with `text:` from `Content`.
- Prefer MVU preview over Platforms/*.st for desktop.
