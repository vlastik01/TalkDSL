# Migration gap — DisplaySnackbarInModalButtonClicked

- **Category:** `Other`
- **Source:** `SnackbarPage.DisplaySnackbarInModalButtonClicked` / `PushModalAsync`
- **Message:** Native modal navigation + anchored Snackbar host not available in MVP.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #isModalOpen -> false.
    #isClosingModal -> false.
    #snackbarShown -> false.
    #snackbarText -> ''.
    #status -> ''
}.

"In update:model:"
#displaySnackbarInModalButtonClicked -> [
    | next |
    next := model.
    next := next at: #isModalOpen putImmutable: true.
    next := next at: #isClosingModal putImmutable: false.
    next := next at: #snackbarShown putImmutable: false.
    next := next at: #snackbarText putImmutable: ''.
    next withCmd: (Cmd animate: #snackbarModalSheet)
].

#closeModal -> [
    | next |
    next := model at: #isClosingModal putImmutable: true.
    next withCmd: (Cmd batch: #(
        (Cmd animate: #snackbarModalSheet)
        (Cmd delay: 220 dispatch: #finishCloseModal)
    ))
].

#finishCloseModal -> [
    model
        at: #isModalOpen putImmutable: false;
        at: #isClosingModal putImmutable: false
].

"In view:dispatch:"
((model at: #isModalOpen) == true) ifTrue: [ ^ self modalBody: model dispatch: dispatch ].
((model at: #isClosingModal) == true) ifTrue: [ ^ self modalBody: model dispatch: dispatch ].

modalBody: model dispatch: dispatch [
    ^ VerticalStack new
        animationKey: #snackbarModalSheet;
        animate: (((model at: #isClosingModal) == true)
            ifTrue: [ #{ #kind -> #slideDown. #to -> 140. #ms -> 220 } ]
            ifFalse: [ #{ #kind -> #slideUp. #to -> 140. #ms -> 220 } ]);
        "..."
        yourself
]
```

## Host / emitter notes

- `PushModalAsync` can be modeled as a derived full-page body (`#isModalOpen`) instead of imperative navigation.
- The reusable part is the `animationKey:` + `Cmd animate:` + delayed `#finishCloseModal` pattern.
- `#slideUp` / `#slideDown` are Live host chrome animations; native emitters may no-op unless they wire the same key.
