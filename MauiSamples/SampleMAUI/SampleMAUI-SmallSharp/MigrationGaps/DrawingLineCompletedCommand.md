# Migration gap — DrawingLineCompletedCommand

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/DrawingViewViewModel.cs:1`
- **Message:** Unsupported C# statement: `Logs = "DrawingLineCompletedCommand executed." + Environment.NewLine + $"Line points count: {line...`
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling DrawingLineCompletedCommand_* share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#drawingLineCompleted -> [
    | next count log |
    count := ((msg at: #value) == nil) ifTrue: [ 10 ] ifFalse: [ msg at: #value ].
    log := 'DrawingLineCompletedCommand executed.', String crlf, 'Line points count: ', count asString, String crlf, (model at: #logs) asString.
    next := model at: #logs putImmutable: log.
    next at: #status putImmutable: ('Line completed (' , count asString , ' pts)')
].
```

## Host / emitter notes

- Mirror AddNewLineCommand logging in #logs.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/DrawingViewViewModel.cs:1
MAUI type: DrawingLineCompletedCommand on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

