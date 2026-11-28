# Migration gap — ToggleGridState

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Layouts/StateContainerViewModel.cs:1`
- **Message:** Unsupported C# statement: `GridState = GridState switch 	{ 		StateKey.ReplaceGrid => null, 		_ => StateKey.ReplaceGrid 	};`
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#toggleGridState -> [
    | next cur |
    cur := (model at: #gridState) asString.
    next := (cur == 'ReplaceGrid')
        ifTrue: [ model at: #gridState putImmutable: '' ]
        ifFalse: [ model at: #gridState putImmutable: 'ReplaceGrid' ].
    next at: #status putImmutable: ('GridState: ' , (next at: #gridState) asString)
].
```

## Host / emitter notes

- Toggle #gridState between empty and ReplaceGrid.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Layouts/StateContainerViewModel.cs:1
MAUI type: ToggleGridState on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

