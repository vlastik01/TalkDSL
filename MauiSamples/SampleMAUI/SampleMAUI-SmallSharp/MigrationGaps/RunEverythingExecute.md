# Migration gap — RunEverythingExecute

- **Category:** `Other`
- **Source:** `Maui/src/CommunityToolkit.Maui.DeviceTests.Runners/VisualRunner/ViewModels/HomeViewModel.cs:94`
- **Message:** Unsupported C# statement: `IsBusy = true;`
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: RunEverythingExecute"
"Unsupported C# statement: `IsBusy = true;`"
^ model
```

## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#runEverything -> [
    | next |
    next := model at: #isBusy putImmutable: true.
    next at: #status putImmutable: 'Run Everything started (test runner stub)'
].
#todoGap -> [
    model at: #isBusy putImmutable: true
].
```

