# Migration gap — Board

- **Category:** `HandlerOrControl`
- **Source:** BugSweeper `<local:Board>` AbsoluteLayout (alias of BugBoard)
- **Message:** Same remigrate as `BugBoard` — first-class TalkDSL widget + Live host.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling of BugBoard.

## Implemented Smalltalk

```smalltalk
#boardFlagged -> [
    model at: #flaggedTileCount putImmutable: (msg at: #value)
].
#boardStarted -> [
    | next |
    next := model at: #isGameInProgress putImmutable: true.
    next := next at: #gameRibbon putImmutable: ''.
    next := next at: #showPlayAgain putImmutable: false.
    next withCmd: (Cmd delay: 1000 key: #bugTimer msg: #{ #type -> #sampleMsg. #msg -> #boardTick })
].
#boardTick -> [
    | next sec |
    ((model at: #isGameInProgress) == true) ifFalse: [ ^ model ].
    sec := ((model at: #timeText) asString bugTimerNextSecond).
    next := model at: #timeText putImmutable: sec.
    next withCmd: (Cmd delay: 1000 key: #bugTimer msg: #{ #type -> #sampleMsg. #msg -> #boardTick })
].
#boardEnded -> [
    | next won |
    won := (msg at: #value) == true.
    next := model at: #isGameInProgress putImmutable: false.
    next := next at: #gameRibbon putImmutable: (won ifTrue: [ 'congrats' ] ifFalse: [ 'consolation' ]).
    next at: #showPlayAgain putImmutable: true
].
#playAgainButtonClicked -> [
    | next gen |
    gen := ((model at: #boardGeneration) asString asInteger) + 1.
    next := model at: #boardGeneration putImmutable: gen.
    next := next at: #flaggedTileCount putImmutable: 0.
    next := next at: #timeText putImmutable: '0:00'.
    next := next at: #gameRibbon putImmutable: ''.
    next := next at: #showPlayAgain putImmutable: false.
    next at: #isGameInProgress putImmutable: false
].
```

## Host / emitter notes

See `BugBoard.md`. Diagnostic subject `Board` demotes to this catalog entry; remigrate emits `BugBoard new`.
