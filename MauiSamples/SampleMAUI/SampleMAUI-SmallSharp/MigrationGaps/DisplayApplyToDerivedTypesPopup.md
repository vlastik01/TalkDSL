# Migration gap — DisplayApplyToDerivedTypesPopup

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/StylePopupViewModel.cs:36`
- **Message:** Local declaration uses unsupported C# expression: `var popup = new ApplyToDerivedTypesPopup();`
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#displayApplyToDerivedTypesPopup -> [
    model at: #status putImmutable: 'ApplyToDerivedTypesPopup requested (overlay stub)'
].
```

## Host / emitter notes

- Popup chrome is MVU `#status` until first-class Popup host.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/StylePopupViewModel.cs:36
MAUI type: DisplayApplyToDerivedTypesPopup on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

