# Migration gap — ToggleImageButton

- **Category:** `Other`
- **Source:** `IconTintColorBehaviorViewModel` image switch expression
- **Message:** Unsupported `ToggleableImageSource` switch between assets.
- **Status:** Resolved (bundled SmallSharp catalog). Complements bundled `ChangeColor.md`.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#toggleImageButton -> [
    | next src |
    src := (model at: #toggleableImageSource) asString.
    src := (src == 'dotnet_bot.png') ifTrue: [ 'shield.png' ] ifFalse: [ 'dotnet_bot.png' ].
    next := model at: #toggleableImageSource putImmutable: src.
    next at: #status putImmutable: ('Image ' , src)
].
```

## Host / emitter notes

- Bind `Image` `source:` to `#toggleableImageSource`; `onTap:` → `#toggleImageButton`.
- Tint cycling remains `#changeColor` (see `ChangeColor.md`).