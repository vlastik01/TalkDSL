# Migration gap — PickFolderStatic

- **Category:** `Other`
- **Source:** MAUI `FolderPickerViewModel.PickFolderStatic`
- **Message:** Permission guard + `FolderPicker.PickAsync` await.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `PickFolderStatic_*` share subject.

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

- Native folder picker via interop only when product requires real paths; samples use declarative stub.