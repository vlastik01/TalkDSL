# Migration gap — PickFolderStatic

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/FolderPickerViewModel.cs:72`
- **Message:** Complex conditional statement: `if (!await ArePermissionsGranted()) 		{ 			return; 		}`
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/PickFolderStatic.md`; apply in Shared `CommunityToolkitMauiSample.st` — `FolderPickerPageApp` (`#pickFolderStatic`)). Sibling `PickFolderStatic_*` gaps share subject.

## Implemented Smalltalk

Static pick → MVU `#pickedFolder` stub after permission flag (`FolderPickerPageApp`).

```smalltalk
"In init"
#permissionsGranted -> true.
#pickedFolder -> ''.

"In update:model:"
#pickFolderStatic -> [
    ((model at: #permissionsGranted) == true)
        ifTrue: [
            (model
                at: #pickedFolder putImmutable: '/DCIM'
                at: #status putImmutable: 'Folder picked: /DCIM')
        ]
        ifFalse: [ model at: #status putImmutable: 'Permissions not granted' ]
].

"In view:dispatch:"
onTap: [ dispatch value: #pickFolderStatic ];
add: (Label new text: (model at: #pickedFolder) asString; yourself);
```

## Host / emitter notes

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/PickFolderStatic.md` when remigrating other projects.
