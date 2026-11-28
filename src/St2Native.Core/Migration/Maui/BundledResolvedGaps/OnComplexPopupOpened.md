# Migration gap — OnComplexPopupOpened

- **Category:** `Other`
- **Source:** MAUI `PopupsViewModel` overlay color `while` loop
- **Message:** Unsupported `WhileStatement` animating `PageOverlayBackgroundColor`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `OnComplexPopupOpened_*` share subject.

## Implemented Smalltalk

Replace infinite loop with single MVU color sample (`PopupsPageApp` `#complexPopupOpened`).

```smalltalk
"In init"
#pageOverlayBackgroundColor -> '#80000080'.

"In update:model:"
#complexPopupOpened -> [
    | colors idx |
    colors := #('#80FF0000' '#8000FF00' '#800000FF' '#80FFFF00').
    idx := ((model at: #overlayTick) + 1) \\ colors size.
    (model
        at: #overlayTick putImmutable: idx
        at: #pageOverlayBackgroundColor putImmutable: (colors at: idx))
        at: #status putImmutable: 'complex popup opened'
].

"In view:dispatch:"
"Full-screen behind overlay:"
add: (Card new alignment: #stretch; backgroundColor: (model at: #pageOverlayBackgroundColor); yourself);
```

## Host / emitter notes

- Use stepped `#overlayTick` instead of cancellation-token loops; optional `Cmd` for timed advance later.