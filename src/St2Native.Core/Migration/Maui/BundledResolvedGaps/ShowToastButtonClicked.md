# Migration gap — ShowToastButtonClicked

- **Category:** `Other`
- **Source:** `ToastPage.ShowToastButtonClicked`
- **Message:** Native `Toast.Make(...).Show(...)` host not available in MVP.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #toastShown -> false.
    #toastText -> ''.
    #toastFontSize -> 14.
    #status -> ''
}.

"In update:model:"
#showToastButtonClicked -> [
    | next |
    next := model.
    next := next at: #toastShown putImmutable: true.
    next := next at: #toastText putImmutable: 'This is a default Toast.'.
    next := next at: #toastFontSize putImmutable: 14.
    next := next at: #status putImmutable: 'Toast shown'.
    next withCmd: (Cmd delay: 2000 dispatch: #toastTimedOut)
].

#showCustomToastButtonClicked -> [
    | next |
    next := model.
    next := next at: #toastShown putImmutable: true.
    next := next at: #toastText putImmutable: 'This is a big Toast.'.
    next := next at: #toastFontSize putImmutable: 30.
    next := next at: #status putImmutable: 'Custom toast shown'.
    next withCmd: (Cmd delay: 3500 dispatch: #toastTimedOut)
].

#toastTimedOut -> [
    model
        at: #toastShown putImmutable: false;
        at: #toastText putImmutable: '';
        at: #status putImmutable: 'Toast dismissed'
].
```

## Host / emitter notes

- Represent Toast as transient inline chrome (`Card`/`Label`) until a toolkit-native toast host exists.
- Keep the duration declarative via `Cmd delay:` so the same MVU logic works in Live and emitters.
