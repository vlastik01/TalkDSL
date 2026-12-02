# Migration gap — IsListNullOrEmptyConverter

- **Category:** `Other`
- **Source:** `IsListNullOrEmptyConverterPage` Label + Clear List + CollectionView
- **Message:** Label mirrored raw list; Clear wrote `#items` instead of `#stringItemSource`.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#clearCollection -> [
    model at: #stringItemSource putImmutable: #( )
].

add: (Label new text: ((model at: #stringItemSource) isEmpty) asString; bold; color: #red; yourself).
```

## Host / emitter notes

- Interpreter: list `isEmpty` / `notEmpty`; bool `asString` → `True`/`False`.
- Emitter maps `IsListNullOrEmptyConverter` Text bindings to `((model at: #key) isEmpty) asString`.
