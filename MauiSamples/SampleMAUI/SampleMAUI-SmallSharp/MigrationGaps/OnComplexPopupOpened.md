# Migration gap — OnComplexPopupOpened

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Views/Popup/PopupsViewModel.cs:40`
- **Message:** Unsupported C# statement kind 'WhileStatement': `while (!token.IsCancellationRequested) 		{ 			PageOverlayBackgroundColor = Color.FromRgba(Random....`
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/OnComplexPopupOpened.md`; apply in Shared `CommunityToolkitMauiSample.st` — `PopupsPageApp` (`#complexPopupOpened`)). Sibling `OnComplexPopupOpened_*` gaps share subject.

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

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/OnComplexPopupOpened.md` when remigrating other projects.
