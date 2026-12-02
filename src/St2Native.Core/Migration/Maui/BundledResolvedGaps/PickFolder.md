# Migration gap — PickFolder

- **Category:** `Other`
- **Source:** `FolderPickerViewModel.PickFolder`
- **Message:** Permissions + FolderPicker platform API.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init:"
#permissionsGranted -> true.
#isAlertOpen -> false.
#alertTitle -> ''.
#alertBody -> ''.

"In update:model:"
#pickFolder -> [
    ((model at: #permissionsGranted) == true)
        ifTrue: [
            model withCmd: ((FolderPicker pickInitial: 'userProfile')
                toCmdKey: #pickFolder
                onSuccess: [ :folder | #{ #type -> #sampleMsg. #msg -> #{ #type -> #folderPicked. #folder -> folder. #includeFileCount -> false } } ]
                onError: [ :err | #{ #type -> #sampleMsg. #msg -> #{ #type -> #folderPickFailed. #error -> err } } ])
        ]
        ifFalse: [ model at: #status putImmutable: 'Storage permission is not granted.' ]
].
```

## Host / emitter notes

- Live / desktop host registers `StTask.FolderPickAsyncHost` → Avalonia `StorageProvider.OpenFolderPickerAsync`.
- Success opens an alert Overlay (`#folderPicked`); cancel/error uses `#folderPickFailed`.
