# Migration gap — DisplayToastInModalButtonClicked

- **Category:** `Other`
- **Source:** `ToastPage.DisplayToastInModalButtonClicked` / `PushModalAsync`
- **Message:** Native modal navigation + Toast host not available in MVP.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #isModalOpen -> false.
    #isClosingModal -> false.
    #toastShown -> false.
    #toastText -> ''.
    #status -> ''
}.

"In update:model:"
#displayToastInModalButtonClicked -> [
    | next |
    next := model.
    next := next at: #isModalOpen putImmutable: true.
    next := next at: #isClosingModal putImmutable: false.
    next := next at: #toastShown putImmutable: false.
    next := next at: #toastText putImmutable: ''.
    next withCmd: (Cmd animate: #toastModalSheet)
].

#displayModalToast -> [
    | next |
    next := model.
    next := next at: #toastShown putImmutable: true.
    next := next at: #toastText putImmutable: 'Toast in a Modal Page'.
    next withCmd: (Cmd delay: 2000 dispatch: #toastTimedOut)
].

#closeModal -> [
    | next |
    next := model at: #isClosingModal putImmutable: true.
    next withCmd: (Cmd batch: #(
        (Cmd animate: #toastModalSheet)
        (Cmd delay: 220 dispatch: #finishCloseModal)
    ))
].
```

## Host / emitter notes

- Reuse the same modal-sheet pattern as Snackbar: stateful page replacement plus `animationKey:` / `Cmd animate:`.
- Keep `Display Toast` and `Back` inside the derived modal body; no imperative `Navigation.PushModalAsync`.
