# Migration gap — ToggleFullPageState

- **Category:** `Other`
- **Source:** `StateContainerViewModel.ToggleFullPageState` (switch Loading ↔ null)
- **Message:** Unsupported switch expression assignment.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{ #fullPageState -> ''. #status -> '' }.

"In update:model:"
#toggleFullPageState -> [
    | cur next |
    cur := model at: #fullPageState.
    next := ((cur asString = 'Loading') or: [ cur == #Loading ])
        ifTrue: [ model at: #fullPageState putImmutable: '' ]
        ifFalse: [ model at: #fullPageState putImmutable: 'Loading' ].
    next at: #status putImmutable: ('FullPageState: ' , (next at: #fullPageState) asString)
].
```

## Host / emitter notes

- StateContainer views: show loading `Label` when `#fullPageState` is `Loading`.
- Same toggle pattern as `#toggleGridState` / `#toggleNotFoundState` on the page.