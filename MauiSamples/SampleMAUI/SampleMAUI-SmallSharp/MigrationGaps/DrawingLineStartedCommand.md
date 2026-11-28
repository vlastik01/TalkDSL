# Migration gap — DrawingLineStartedCommand

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/DrawingViewViewModel.cs:1`
- **Message:** Unsupported C# statement: `Logs = "DrawingLineStartedCommand executed." + Environment.NewLine + $"Point: {point.X}:{point.Y}...`
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#drawingLineStarted -> [
    | next x y line log |
    x := 0.
    y := 0.
    (msg at: #value) isKindOf: Dictionary ifTrue: [
        x := ((msg at: #value) at: #x) ifNil: [ 0 ].
        y := ((msg at: #value) at: #y) ifNil: [ 0 ]
    ].
    line := 'DrawingLineStartedCommand executed.', '
Point: ', x asString, ':', y asString.
    log := line, '
', (model at: #logs) asString.
    next := model at: #logs putImmutable: log.
    next at: #status putImmutable: line
].
```


## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/DrawingViewViewModel.cs:1
MAUI type: DrawingLineStartedCommand on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

