# Migration gap — OnAnimation

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/AnimationBehaviorViewModel.cs:1`
- **Message:** Unsupported C# statement: `Snackbar.Make($"{nameof(AnimationCommand)} is triggered.").Show(token);`
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: OnAnimation"
"Unsupported C# statement: `Snackbar.Make($"{nameof(AnimationCommand)} is triggered.").Show(token);`"
^ model
```

## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#animation -> [
    model at: #status putImmutable: 'AnimationCommand is triggered.'
].
```

