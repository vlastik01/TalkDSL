# Migration gap — HandleItemSelected

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Converters/SelectedItemEventArgsConverterViewModel.cs:27`
- **Message:** Complex conditional statement: `if (text is not null) 		{ 			LabelText = $"{text} has been selected"; 			ItemSelected = null; 		}`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#handleItemSelected -> [
    | next text |
    text := (msg at: #value).
    next := (text == nil)
        ifTrue: [ model ]
        ifFalse: [
            (model at: #labelText putImmutable: (text asString , ' has been selected'))
                at: #itemSelected putImmutable: ''
        ]
].
```


## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Converters/SelectedItemEventArgsConverterViewModel.cs:27
MAUI type: HandleItemSelected on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

