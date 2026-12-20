# Migration gap — PushModalPage

Shell `view:` keeps the list under the modal with `ModalPageChrome stackBase:modal:model:` (MAUI `PushModalAsync` does not replace the underlying page).

- **Category:** `Navigation`
- **Source:** `Navigation.PushModalAsync` / `PopModalAsync`
- **Message:** Modal page was not a declarative page swap.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
#pushModal -> [
    | item next |
    item := msg at: #value.
    next := model at: #page putImmutable: #detail.
    next := next at: #name putImmutable: (item at: #name).
    ModalPageChrome withModal: #push model: next
].

#dismissButtonClicked -> [
    ModalPageChrome withModalPop: model
].

#popModal -> [
    ModalPageChrome withModalPop: model
].

#modalPopFinished -> [
    | next |
    next := model at: #page putImmutable: #main.
    next at: #modalTransition putImmutable: #none
].
```

## Host / emitter notes

`TalkDSLModalPageEmitter` writes the shell. `view:dispatch:` keeps the list under the modal with `ModalPageChrome stackBase:modal:model:` (Overlay) — same as MAUI `PushModalAsync`. Open slides up; dismiss slides down then `#modalPopFinished` returns to the list. Live full-page `#slideUp` / `#slideDown` stay opaque. See `ModalPageChrome.md`.

`TalkDSLMvuEmitter` turns `CollectionView.ItemTemplate` into `itemRows:` / `itemRow:`. `{Binding Name}` becomes `item at: #name`. Row `onTap:` dispatches `#pushModal` with the item dictionary:

```smalltalk
^ items inject: (VerticalStack new spacing: 0; yourself) into: [ :col :item |
    col add: (self itemRow: item dispatch: dispatch)
]
```

Code-behind `new Contact { Name = "..." }` seeds `#items`, including initials from the name. `VerticalOptions` maps to `verticalAlignment:`. Remigrate copies `ModalPageChrome.st` + `Anim.st` when `UsesModalNavigation`.
