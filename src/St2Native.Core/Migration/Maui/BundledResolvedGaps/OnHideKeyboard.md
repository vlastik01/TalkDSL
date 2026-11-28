# Migration gap — OnHideKeyboard

- **Category:** `Other`
- **Source:** `KeyboardExtensionsViewModel.HideKeyboardAsync`
- **Message:** Unsupported `await view.HideKeyboardAsync(token)`.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Treat hide/show as synchronous success in MVP; store human-readable `#operationResult`.

```smalltalk
"In update:model:"
#hideKeyboard -> [
    model
        at: #operationResult putImmutable: 'Hide Succeeded'
        at: #status putImmutable: 'Hide keyboard (MVP noop)'
].
#showKeyboard -> [
    model
        at: #operationResult putImmutable: 'Show Succeeded'
        at: #status putImmutable: 'Show keyboard (MVP noop)'
].
```

## Host / emitter notes

- Platform focus/keyboard via interop when needed; samples only update status labels.
- `onTap:` already dispatches `#{ #type -> #hideKeyboard. #value -> … }`.