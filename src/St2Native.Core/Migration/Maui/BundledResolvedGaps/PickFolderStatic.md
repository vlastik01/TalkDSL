# Migration gap — PickFolderStatic

- **Category:** `Other`
- **Source:** `FolderPickerViewModel.PickFolderStatic`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#pickFolderStatic -> [
    ((model at: #permissionsGranted) == true)
        ifTrue: [
            (model
                at: #pickedFolder putImmutable: '/DCIM')
                at: #status putImmutable: 'Folder is picked: /DCIM'
        ]
        ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
].
```
