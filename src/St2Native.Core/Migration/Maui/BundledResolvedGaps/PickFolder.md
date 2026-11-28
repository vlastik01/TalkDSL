# Migration gap — PickFolder

- **Category:** `Other`
- **Source:** `FolderPickerViewModel` permission gate
- **Message:** Complex conditional statement: `if (!await ArePermissionsGranted()) { return; }`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Early-return when `#permissionsGranted` is false.

```smalltalk
"In update:model:"
#pickFolder -> [
    | next |
    ((model at: #permissionsGranted) == true) ifFalse: [ ^ model ].
    next := model at: #pickedFolder putImmutable: '~/UserProfile/DCIM'.
    next at: #status putImmutable: 'Folder picked (declarative stub)'
].
```

## Host / emitter notes

- Prefer declarative MVU in `FolderPickerPageApp` over Platforms/*.st.
- Catalog symbol: `#pickFolder` (also ` #todoGap` when subject matches).
