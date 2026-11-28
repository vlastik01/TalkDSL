# Migration gap — PickFolder

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/FolderPickerViewModel.cs:52`
- **Message:** Complex conditional statement: `if (!await ArePermissionsGranted()) { return; }`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `FolderPickerPageApp` — Shared merge deferred (batch collision guard).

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

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/PickFolder.md`).
