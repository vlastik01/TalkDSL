# Migration gap — SetTo0Command

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/ProgressBarAnimationBehaviorViewModel.cs:1`
- **Message:** Unsupported C# statement: `SetProgress(0);`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#setTo0 -> [
  (model at: #progress putImmutable: 0.0)
    at: #status putImmutable: 'Progress set to 0'
].
#setTo50 -> [
  (model at: #progress putImmutable: 0.5)
    at: #status putImmutable: 'Progress set to 50%'
].
#setTo100 -> [
  (model at: #progress putImmutable: 1.0)
    at: #status putImmutable: 'Progress set to 100%'
].
```


## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/ProgressBarAnimationBehaviorViewModel.cs:1
MAUI type: SetTo0Command on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

