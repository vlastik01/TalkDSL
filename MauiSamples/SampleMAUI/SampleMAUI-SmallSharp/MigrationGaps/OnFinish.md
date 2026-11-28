# Migration gap — OnFinish

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/UpdatingPopupViewModel.cs:37`
- **Message:** Complex conditional statement: `if (Application.Current?.Windows[0].Page is not Page currentPage) 		{ 			throw new InvalidOperati...`
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#onFinish -> [
    | next |
    next := model at: #isPopupOpen putImmutable: false.
    next at: #status putImmutable: 'Updating popup finished'
].
```

## Host / emitter notes

- Close via #isPopupOpen false + #status.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/UpdatingPopupViewModel.cs:37
MAUI type: OnFinish on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

