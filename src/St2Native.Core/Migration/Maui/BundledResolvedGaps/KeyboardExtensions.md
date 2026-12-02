# Migration gap — KeyboardExtensions

- **Category:** `Other`
- **Source:** `KeyboardExtensionsPage` Show/Hide/IsSoftKeyboardShowing
- **Message:** Soft keyboard platform APIs.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#showKeyboard -> [
    (model
        at: #isKeyboardShowing putImmutable: true)
        at: #operationResult putImmutable: 'Show Succeeded'
].
#hideKeyboard -> [
    (model
        at: #isKeyboardShowing putImmutable: false)
        at: #operationResult putImmutable: 'Hide Succeeded'
].
#isKeyboardShowing -> [
    ((model at: #isKeyboardShowing) == true)
        ifTrue: [ model at: #operationResult putImmutable: 'Soft Input Is Currently Showing' ]
        ifFalse: [ model at: #operationResult putImmutable: 'Soft Input Is Currently Hidden' ]
].
```

## Host / emitter notes

- Desktop Live simulates soft-keyboard state via `#isKeyboardShowing`.
