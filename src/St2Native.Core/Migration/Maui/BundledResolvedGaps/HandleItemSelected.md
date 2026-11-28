# Migration gap — HandleItemSelected

- **Category:** `Other`
- **Source:** `SelectedItemEventArgsConverterViewModel.HandleItemSelected`
- **Message:** Unsupported null-check + `LabelText` / `ItemSelected` assignment.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#handleItemSelected -> [
    | next text |
    text := (msg at: #value).
    next := (text == nil)
        ifTrue: [ model ]
        ifFalse: [
            (model at: #labelText putImmutable: (text asString , ' has been selected'))
                at: #itemSelected putImmutable: ''
        ]
].
```

## Host / emitter notes

- `ListView` `onSelect:` → `dispatch value: #{ #type -> #handleItemSelected. #value -> item asString }`.
- Clears `#itemSelected` after handling like MAUI converter sample.