# Migration gap — Button Pressed VisualState

- **Category:** `Other`
- **Source:** MAUI Button `VisualState` `Pressed` Background and Opacity
- **Message:** A click left the button on its hover fill, so Add Note gave no pressed feedback.
- **Status:** Resolved (style catalog stamps Pressed setters; Live, desktop, Swift, and Kotlin hold them).

## Implemented Smalltalk

```smalltalk
add: (Button new
    text: 'Add Note';
    backgroundColor: '{AppThemeBinding Light=#512BD4, Dark=#A893FF}';
    pressedBackgroundColor: '{AppThemeBinding Light=#3E1DB0, Dark=#C2B3FF}';
    yourself).
add: (Button new
    text: 'Settings';
    backgroundColor: '{AppThemeBinding Light=#ECE7FF, Dark=#2D2363}';
    pressedOpacity: 0.7;
    yourself).
```

## Host / emitter notes

- Harvest `VisualState` `Pressed` Background into `pressedBackgroundColor:` and Opacity into `pressedOpacity:`.
- A derived Style that replaces `VisualStateManager` drops the inherited pressed fill. Tonal Pressed is Opacity 0.7.
- Live and desktop host Avalonia `Button`. Fluent `:pressed` scales to 0.98 and paints `ButtonBackgroundPressed` from the declared fill.
- SwiftUI uses `Button` with `.buttonStyle(.borderedProminent)`, `.tint`, and `.buttonBorderShape`. That style already dims on press.
- Compose Material3 `Button` keeps its ripple while pressed.
