# Migration gap — MaxLengthReached

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/MaxLengthReachedBehaviorViewModel.cs:1`
- **Message:** Unsupported C# statement: `CommandExecutionText += string.Format("MaxLength reached with value: '{0}'.", text) + Environment...`
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: MaxLengthReached"
"Unsupported C# statement: `CommandExecutionText += string.Format("MaxLength reached with value: '{0}'.", text) + Environment...`"
^ model
```

## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#maxLengthReached -> [
    | next line text |
    text := (msg at: #value) ifNil: [ '' ] ifNotNil: [ (msg at: #value) asString ].
    line := 'MaxLength reached with value: ''', text, '''.'.
    next := model at: #commandExecutionText putImmutable: line , ' ' , (model at: #commandExecutionText) asString.
    next at: #status putImmutable: 'MaxLengthReached'
].
#behavior_MaxLengthReachedBehavior -> [
    model at: #status putImmutable: 'MaxLengthReached (use TextField maxLength + #maxLengthReached)'
].
```

