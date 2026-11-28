# Migration gap — OnShowKeyboard

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Extensions/KeyboardExtensionsViewModel.cs:60`
- **Message:** Local declaration uses unsupported C# expression: `bool isSuccessful = await view.ShowKeyboardAsync(token);`
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#showKeyboard -> [
    | next |
    next := model at: #operationResult putImmutable: 'Show Succeeded'.
    next at: #status putImmutable: 'Show Succeeded'
].
```

## Host / emitter notes

- Store outcome in #operationResult.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Extensions/KeyboardExtensionsViewModel.cs:60
MAUI type: OnShowKeyboard on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

