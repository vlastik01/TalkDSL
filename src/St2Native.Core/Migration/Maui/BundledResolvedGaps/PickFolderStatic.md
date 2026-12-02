# Migration gap — PickFolderStatic

- **Category:** `Other`
- **Source:** `FolderPickerViewModel.PickFolderStatic`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#pickFolderStatic -> [
    ((model at: #permissionsGranted) == true)
        ifTrue: [
            model withCmd: ((FolderPicker pickInitial: 'DCIM')
                toCmdKey: #pickFolderStatic
                onSuccess: [ :folder | #{ #type -> #sampleMsg. #msg -> #{ #type -> #folderPicked. #folder -> folder. #includeFileCount -> true } } ]
                onError: [ :err | #{ #type -> #sampleMsg. #msg -> #{ #type -> #folderPickFailed. #error -> err } } ])
        ]
        ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
].
```
