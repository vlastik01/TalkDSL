# Migration gap — SetTo50Command

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/ProgressBarAnimationBehaviorViewModel.cs:1`
- **Message:** Unsupported C# statement: `SetProgress(0.5);`
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: SetTo50Command"
"Unsupported C# statement: `SetProgress(0.5);`"
^ model
```

## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#setTo50 -> [
    model at: #progress putImmutable: 0.5
].
#setTo50Command -> [
    model at: #progress putImmutable: 0.5
].
```

