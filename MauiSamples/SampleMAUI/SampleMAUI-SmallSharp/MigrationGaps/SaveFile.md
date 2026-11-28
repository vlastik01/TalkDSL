# Migration gap — SaveFile

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/FileSaverViewModel.cs:32`
- **Message:** Complex conditional statement: `if (!await ArePermissionsGranted()) 		{ 			return; 		}`
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#saveFile -> [
    (model at: #permissionsGranted) == true
        ifTrue: [ model at: #status putImmutable: 'File saved (MVU stub path)' ]
        ifFalse: [ model at: #status putImmutable: 'Permission not granted — save aborted' ]
].
```

## Host / emitter notes

- Early-return on #permissionsGranted false.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/FileSaverViewModel.cs:32
MAUI type: SaveFile on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

