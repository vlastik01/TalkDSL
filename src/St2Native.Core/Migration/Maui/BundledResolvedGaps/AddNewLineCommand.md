# Migration gap — AddNewLineCommand

- **Category:** `Other`
- **Source:** `DrawingViewViewModel` / DrawingView `AddNewLineCommand`
- **Message:** Unsupported C# for canvas size (NaN/`<= 1` → 200) and `Lines.Add(new DrawingLine…)`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `AddNewLineCommand_2` / `_3` share subject.

## Implemented Smalltalk

MAUI reads `DrawingView` size (fallback 200), generates points, appends a `DrawingLine`. SmallSharp keeps `#lines` as string summaries (`#canvasWidth` / `#canvasHeight` with the same `> 1` fallback). DrawingView chrome is a separate control gap.

```smalltalk
"In update:model:"
#todoGap -> [ model ].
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
    next := next at: #logs putImmutable: ('ClearLinesCommand executed.', String crlf, (model at: #logs) asString).
    next at: #status putImmutable: 'Cleared lines'
].
```

## Host / emitter notes

- Prefer list + `ListView` over native DrawingView / Random / PointF for this command body.
- Optional later: first-class `DrawingView` widget + real point lists.
