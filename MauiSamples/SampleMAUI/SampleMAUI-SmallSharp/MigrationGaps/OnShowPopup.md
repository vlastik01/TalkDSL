# Migration gap — OnShowPopup

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/PopupSizingIssuesViewModel.cs:40`
- **Message:** Local declaration uses unsupported C# expression: `var popup = new Popup();`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #padding -> 6.
    #margin -> 12.
    #popupVisible -> false.
    #status -> ''
}.

"In update:model:"
#showPopup -> [
    | next |
    next := model at: #popupVisible putImmutable: true.
    next at: #status putImmutable: ('Popup shown (padding ', (model at: #padding) asString, ', margin ', (model at: #margin) asString, ')')
].
#dismissPopup -> [
    model at: #popupVisible putImmutable: false
].
```


## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/PopupSizingIssuesViewModel.cs:40
MAUI type: OnShowPopup on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

