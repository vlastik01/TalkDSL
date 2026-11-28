# Migration gap — OnIsKeyboardShowing

- **Category:** `Other`
- **Source:** `KeyboardExtensionsViewModel` `IsSoftKeyboardShowing()`
- **Message:** Complex conditional statement: `if (view.IsSoftKeyboardShowing()) { OperationResult = ...`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Uses `#keyboardVisible` model flag instead of platform API.

```smalltalk
"In update:model:"
#isKeyboardShowing -> [
    | showing next |
    showing := (model at: #keyboardVisible) == true.
    next := model at: #operationResult putImmutable: (
        showing ifTrue: [ 'Soft Input Is Currently Showing' ] ifFalse: [ 'Soft Input Is Not Showing' ]
    ).
    next at: #status putImmutable: 'keyboard check'
].
```

## Host / emitter notes

- Prefer declarative MVU in `KeyboardExtensionsPageApp` over Platforms/*.st.
- Catalog symbol: `#isKeyboardShowing` (also ` #todoGap` when subject matches).
