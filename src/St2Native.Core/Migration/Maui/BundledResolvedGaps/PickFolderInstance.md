# Migration gap — PickFolderInstance

- **Category:** `Other`
- **Source:** `FolderPickerViewModel` `PickFolderInstance`
- **Message:** Unsupported permissions await / `new FolderPickerImplementation()`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `PickFolderInstance_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#pickFolderInstance -> [
    model at: #status putImmutable: 'Folder picked (stub path: ~/Documents)'
].
```

## Host / emitter notes

- Prefer `#status` text over native folder picker until Essentials interop exists.
- Optional later: `Cmd pickFolder:` in `smallsharp.interop.json`; same message symbol.