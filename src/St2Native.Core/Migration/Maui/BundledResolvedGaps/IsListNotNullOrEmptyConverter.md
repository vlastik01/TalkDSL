# Migration gap — IsListNotNullOrEmptyConverter

- **Category:** `Other`
- **Source:** `IsListNotNullOrEmptyConverterPage` Label + Clear List + CollectionView
- **Message:** Label mirrored raw list; Clear wrote `#items` instead of `#stringItemSource`.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#clearCollection -> [
    model at: #stringItemSource putImmutable: #( )
].

add: (Label new text: ((model at: #stringItemSource) notEmpty) asString; bold; color: #red; yourself).
```

## Host / emitter notes

- Interpreter: list `notEmpty` / `isEmpty`; bool `asString` → `True`/`False`.
- Emitter maps `IsListNotNullOrEmptyConverter` Text bindings to `((model at: #key) notEmpty) asString`.
