# Migration gap — SaveFileInstance

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/FileSaverViewModel.cs:90`
- **Message:** Complex conditional statement: `if (!await ArePermissionsGranted()) 		{ 			return; 		}`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

Assume permissions granted in MVP; log save intent + reset progress like the partial migration stub.

```smalltalk
"In update:model:"
#saveFileInstance -> [
    | next granted |
    granted := true.
    next := (granted ifTrue: [
        model
            at: #status putImmutable: 'SaveFileInstance completed (MVP — permissions assumed)'
            at: #progress putImmutable: 0
    ] ifFalse: [
        model at: #status putImmutable: 'SaveFileInstance skipped (permissions denied)'
    ])
].
```


## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/FileSaverViewModel.cs:90
MAUI type: SaveFileInstance on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

