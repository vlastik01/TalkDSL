# Migration gap — ToggleImageButton

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/IconTintColorBehaviorViewModel.cs:22`
- **Message:** Unsupported C# statement: `ToggleableImageSource = ToggleableImageSource switch 		{ 			dotnetBotImageFileName => shieldImage...`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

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

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/IconTintColorBehaviorViewModel.cs:22
MAUI type: ToggleImageButton on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

