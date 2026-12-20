# Migration gap — LabelColorResourceName

- **Category:** `Resources`
- **Source:** `Label Text="Green"` when `Colors.xaml` defines `<Color x:Key="Green">`
- **Message:** Style catalog rewrote every attribute whose value matched a Color resource key, so label copy became `#16A34A` instead of `Green`.
- **Status:** Resolved (MauiStyleCatalog).

## Implemented Smalltalk

```smalltalk
"Label Text stays English; only paint props resolve Color keys to hex."
^ HorizontalStack new
    add: (Card new backgroundColor: '#16A34A'; yourself);
    add: (Label new text: 'Green'; yourself);
    yourself
```

## Host / emitter notes

`MauiStyleCatalog.ApplyToNode` only expands color tokens on paint attributes (`Background`, `BackgroundColor`, `TextColor`, `Color`, `Fill`, `Stroke`, …). `Text` / `Title` / placeholders are left as literal strings.
