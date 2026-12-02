# Migration gap — PickFolderInstance

- **Category:** `Other`
- **Source:** `FolderPickerViewModel.PickFolderInstance`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#pickFolderInstance -> [
    ((model at: #permissionsGranted) == true)
        ifTrue: [
            (model
                at: #pickedFolder putImmutable: '~/Documents')
                at: #status putImmutable: 'Folder is picked: ~/Documents'
        ]
        ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
].
```
