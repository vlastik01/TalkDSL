# Migration gap — PickFolderInstance

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/FolderPickerViewModel.cs:91`
- **Message:** Complex conditional statement: `if (!await ArePermissionsGranted()) 		{ 			return; 		}`
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: PickFolderInstance"
"Complex conditional statement: `if (!await ArePermissionsGranted()) 		{ 			return; 		}`"
^ model
```

## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#pickFolderInstance -> [
    model at: #status putImmutable: 'Folder picked (stub path: ~/Documents)'
].
```

