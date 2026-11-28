# Migration gap — AddNewLineCommand

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/DrawingViewViewModel.cs:30`
- **Message:** Local declaration uses unsupported C# expression: `var width = double.IsNaN(drawingView.Width) || drawingView.Width <= 1 ? 200 : drawingView.Width;`
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`DrawingViewPageApp`) via declarative MVU (no Platforms/*.st). Also covers sibling gaps `AddNewLineCommand_2.md` / `_3.md` (height + `Lines.Add`).

## Implemented Smalltalk

MAUI reads `DrawingView` size (fallback 200), generates 10 points, and appends a `DrawingLine`. SmallSharp keeps `#lines` as string summaries (canvas DrawingView is a separate control gap) and uses `#canvasWidth` / `#canvasHeight` with the same `> 1` fallback.

```smalltalk
"In update:model:"
#todoGap -> [ "same body as #addNewLine" ].
#addNewLine -> [
    | next w h n summary log |
    w := ((model at: #canvasWidth) > 1) ifTrue: [ model at: #canvasWidth ] ifFalse: [ 200 ].
    h := ((model at: #canvasHeight) > 1) ifTrue: [ model at: #canvasHeight ] ifFalse: [ 200 ].
    n := ((model at: #lines) size) + 1.
    summary := 'Line ', n asString, ': 10 pts, width 10 @ ', w asString, 'x', h asString.
    next := model at: #lines putImmutable: ((model at: #lines) addImmutable: summary).
    log := 'AddNewLineCommand executed. Lines: ', ((next at: #lines) size) asString, '
', (model at: #logs) asString.
    next := next at: #logs putImmutable: log.
    next at: #status putImmutable: ('Added ', summary)
].
#clearLines -> [
    | next |
    next := model at: #lines putImmutable: #( ).
    next := next at: #logs putImmutable: ('ClearLinesCommand executed.
', (model at: #logs) asString).
    next at: #status putImmutable: 'Cleared lines'
].

"In view:dispatch:"
onTap: [ dispatch value: #addNewLine ];
add: (ListView new items: (model at: #lines); spacing: 8; yourself);
```

## Host / emitter notes

- No native DrawingView / Random / PointF required for this command body.
- Optional later: first-class `DrawingView` widget + real point lists.
- DrawingView control placeholder remains `MigrationGaps/DrawingView.md`.

## Platforms / interop

None for AddNewLine. Prefer list + ListView over `smallsharp.interop.json`.
