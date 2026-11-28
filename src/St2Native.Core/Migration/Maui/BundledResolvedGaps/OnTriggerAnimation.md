# Migration gap — OnTriggerAnimation

- **Category:** `Other`
- **Source:** `AnimationBehaviorViewModel` `AnimateFromViewModelCommand`
- **Message:** Unsupported `ICommand.Execute(CancellationToken.None)`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `OnTriggerAnimation_*` share subject.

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

## Host / emitter notes

- Prefer `withCmd: (Cmd animate: #id)` over imperative `Execute` on ViewModel commands.
- Wire Button `onTap: [ dispatch value: #triggerAnimation ]`.