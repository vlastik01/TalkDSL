# Migration gap — InvertedBoolConverter

- **Category:** `Other`
- **Source:** `InvertedBoolConverterPage` dual Switch with `InvertedBoolConverter`
- **Message:** Both switches bound the same way; mirror was not inverted / disabled.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
add: (Switch new
    isOn: (model at: #isToggled);
    onChange: [ :val | dispatch value: #{ #type -> #setIsToggled. #value -> val } ];
    yourself).
add: (Switch new
    isOn: ((model at: #isToggled) not);
    enabled: false;
    yourself).
```

## Host / emitter notes

- Host: `enabled: false` → `ToggleSwitch.IsEnabled = false`.
- Emitter: `InvertedBoolConverter` → `isOn: ((model at: #isToggled) not)`; `IsEnabled="False"` → `enabled: false`.
