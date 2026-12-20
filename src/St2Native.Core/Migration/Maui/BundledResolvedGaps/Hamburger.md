# Hamburger

- **Status:** Resolved — MAUI Shell flyout icon is a `Hamburger` widget. Three equal bars, no filled disc.

## Implemented Smalltalk

```smalltalk
add: (Hamburger new
    color: '{AppThemeBinding Light=#0D0D0D, Dark=#C3C3C3}';
    margin: '4,0,0,0';
    alignment: #start;
    verticalAlignment: #center;
    onTap: [ dispatch value: #toggleFlyout ];
    yourself).
```

## Host notes

- Live, the desktop emitter, and Android draw the same three bars. `color:` is the bar color.
- The icon has no background. A white circle is not the Shell menu button.
