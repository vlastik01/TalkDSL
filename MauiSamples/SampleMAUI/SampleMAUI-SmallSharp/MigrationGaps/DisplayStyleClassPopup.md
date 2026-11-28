# Migration gap — DisplayStyleClassPopup

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/StylePopupViewModel.cs:57`
- **Message:** Local declaration uses unsupported C# expression: `var popup = new StyleClassPopup();`
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#displayStyleClassPopup -> [
    model at: #status putImmutable: 'StyleClassPopup requested (overlay stub)'
].
```

## Host / emitter notes

- Dispatch from onTap:; surface result in #status.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/StylePopupViewModel.cs:57
MAUI type: DisplayStyleClassPopup on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

