# Migration gap — OnTriggerAnimation

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/AnimationBehaviorViewModel.cs:17`
- **Message:** Unsupported C# statement: `AnimateFromViewModelCommand?.Execute(CancellationToken.None);`
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: OnTriggerAnimation"
"Unsupported C# statement: `AnimateFromViewModelCommand?.Execute(CancellationToken.None);`"
^ model
```

## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#triggerAnimation -> [
    (model at: #status putImmutable: 'Border animation triggered')
        withCmd: (Cmd animate: #animatedBorder)
].
#onTriggerAnimation -> [
    (model at: #status putImmutable: 'AnimateFromViewModelCommand')
        withCmd: (Cmd animate: #animatedBorder)
].
```

