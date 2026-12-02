# Migration gap — AddNewLine

- **Category:** `Other`
- **Source:** `DrawingViewPage` Add new line
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#addNewLine -> [
    | next n line |
    n := ((model at: #lines) size) + 1.
    line := 'Line ' , n asString , ': 10 pts @ ' , (model at: #canvasWidth) asString , 'x' , (model at: #canvasHeight) asString.
    next := model at: #lines putImmutable: ((model at: #lines) addImmutable: line).
    next := next at: #lineCount putImmutable: n.
    next at: #status putImmutable: ('Added ' , line)
].

#clearLines -> [
    | next |
    next := model at: #lines putImmutable: #( ).
    next := next at: #lineCount putImmutable: 0.
    next := next at: #logs putImmutable: ('Cleared | ' , (model at: #logs) asString).
    next at: #status putImmutable: 'Cleared lines'
].

#loadPointsButtonClicked -> [
    | next |
    next := model at: #lines putImmutable: #( 'Loaded line A' 'Loaded line B' 'Loaded line C' ).
    next := next at: #lineCount putImmutable: 3.
    next at: #status putImmutable: 'Loaded 3 sample lines'
].
```

## Host / emitter notes

- Canvas tap can dispatch `#pointDrawn` with `#x`/`#y`.
