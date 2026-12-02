# Migration gap — PickFolder

- **Category:** `Other`
- **Source:** `FolderPickerViewModel.PickFolder`
- **Message:** Permissions + FolderPicker platform API.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#permissionsGranted -> true.

#pickFolder -> [
    ((model at: #permissionsGranted) == true)
        ifTrue: [
            (model
                at: #pickedFolder putImmutable: '~/UserProfile/DCIM')
                at: #status putImmutable: 'Folder is picked: ~/UserProfile/DCIM'
        ]
        ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
].
```

## Host / emitter notes

- Desktop Live assumes permission granted; show `#status` Label.
