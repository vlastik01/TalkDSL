# Migration gap — OnHideKeyboard

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Extensions/KeyboardExtensionsViewModel.cs:38`
- **Message:** Local declaration uses unsupported C# expression: `bool isSuccessful = await view.HideKeyboardAsync(token);`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

Treat hide/show as synchronous success in MVP; store human-readable `#operationResult`.

```smalltalk
"In update:model:"
#hideKeyboard -> [
    model
        at: #operationResult putImmutable: 'Hide Succeeded'
        at: #status putImmutable: 'Hide keyboard (MVP noop)'
].
#showKeyboard -> [
    model
        at: #operationResult putImmutable: 'Show Succeeded'
        at: #status putImmutable: 'Show keyboard (MVP noop)'
].
```


## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Extensions/KeyboardExtensionsViewModel.cs:38
MAUI type: OnHideKeyboard on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

