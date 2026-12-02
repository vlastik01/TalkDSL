# Migration gap — PickFolderInstance

- **Category:** `Other`
- **Source:** `FolderPickerViewModel.PickFolderInstance`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#pickFolderInstance -> [
    ((model at: #permissionsGranted) == true)
        ifTrue: [
            model withCmd: ((FolderPicker pick)
                toCmdKey: #pickFolderInstance
                onSuccess: [ :folder | #{ #type -> #sampleMsg. #msg -> #{ #type -> #folderPicked. #folder -> folder. #includeFileCount -> false } } ]
                onError: [ :err | #{ #type -> #sampleMsg. #msg -> #{ #type -> #folderPickFailed. #error -> err } } ])
        ]
        ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
].
```
