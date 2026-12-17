# Migration gap — Button Disabled VisualState

- **Category:** `Other`
- **Source:** MAUI Button `VisualState` `Disabled` TextColor and Background
- **Message:** `enabled: false` blocked the tap, and the button kept its enabled fill and caption.
- **Status:** Resolved (style catalog stamps Disabled setters; Live, desktop, Swift, and Kotlin paint them).

## Implemented Smalltalk

```smalltalk
add: (Button new
    text: 'Search';
    enabled: ((((model at: #entry1) asString) size) asIntToBool);
    backgroundColor: '{AppThemeBinding Light=#512BD4, Dark=#A893FF}';
    foregroundColor: '{AppThemeBinding Light=#FFFFFF, Dark=#1B0C52}';
    disabledBackgroundColor: '{AppThemeBinding Light=#EFEDF6, Dark=#2A2737}';
    disabledForegroundColor: '{AppThemeBinding Light=#B3AEC2, Dark=#5A566B}';
    yourself).
```

## Host / emitter notes

- Harvest `VisualState` `Disabled` setters from the Button style, including `BasedOn`.
- Live and the desktop host use `disabledBackgroundColor:` and `disabledForegroundColor:` when `enabled:` is false.
- Swift and Kotlin use the same props for the disabled caption and fill.
