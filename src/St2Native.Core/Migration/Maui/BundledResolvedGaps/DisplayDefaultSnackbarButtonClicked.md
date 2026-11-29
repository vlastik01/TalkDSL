# Migration gap — DisplayDefaultSnackbarButtonClicked

- **Category:** `Other`
- **Source:** `SnackbarPage.DisplayDefaultSnackbarButtonClicked`
- **Message:** Native `DisplaySnackbar(...)` helper / toolkit Snackbar host not available in MVP.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #snackbarShown -> false.
    #snackbarText -> ''.
    #snackbarKind -> #none.
    #status -> ''
}.

"In update:model:"
#displayDefaultSnackbarButtonClicked -> [
    | next |
    next := model.
    next := next at: #snackbarShown putImmutable: true.
    next := next at: #snackbarKind putImmutable: #default.
    next := next at: #snackbarText putImmutable: 'This is a Snackbar.\nIt will disappear in 3 seconds.\nOr click OK to dismiss immediately'.
    next := next at: #status putImmutable: 'Snackbar shown. Snackbar.IsShown=True'.
    next withCmd: (Cmd delay: 3000 dispatch: #snackbarTimedOut)
].

#snackbarTimedOut -> [
    model
        at: #snackbarShown putImmutable: false;
        at: #snackbarText putImmutable: '';
        at: #snackbarKind putImmutable: #none;
        at: #status putImmutable: 'Snackbar dismissed. Snackbar.IsShown=False'
].
```

## Host / emitter notes

- Model Snackbar declaratively with inline `Card` / `Label` chrome until a toolkit-native host exists.
- When this runs under an outer shell/root app, wrap delayed sample messages so they dispatch back into the sample update.
