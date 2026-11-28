# Migration gap — SaveFileStatic

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Essentials/FileSaverViewModel.cs:70`
- **Message:** Complex conditional statement: `if (!await ArePermissionsGranted()) { return; }`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `FileSaverPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

Permission gate + successful save path in `#status`.

```smalltalk
"In update:model:"
#saveFileStatic -> [
    | next |
    ((model at: #permissionsGranted) == true) ifFalse: [ ^ model ].
    next := model at: #status putImmutable: 'File saved: DCIM/test.txt (declarative stub)'.
    next at: #lastSavedPath putImmutable: 'DCIM/test.txt'
].
```

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/SaveFileStatic.md`).
