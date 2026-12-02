# Migration gap — EnumToIntConverter

- **Category:** `Other`
- **Source:** `EnumToIntConverterPage` Picker `SelectedIndex` + Label via `EnumToIntConverter`
- **Message:** Empty ListView stub; Label mirrored enum name instead of underlying int.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init"
#allStates -> ('' mauiIssueStateNames).
#selectedState -> 'None'.

"In update:model:"
#selectState -> [
    model at: #selectedState putImmutable: (msg at: #value) asString
].

"In view:dispatch:"
| state |
state := (model at: #selectedState) asString.
add: (Picker new
    items: (model at: #allStates);
    selectedItem: state;
    onSelect: [ :item | dispatch value: #{ #type -> #selectState. #value -> item asString } ];
    yourself).
add: (Label new
    text: (state enumToIntIn: (model at: #allStates)) asString;
    yourself).
```

## Host / emitter notes

- Interpreter: `mauiIssueStateNames`, `enumToIntIn:` (0-based index = contiguous enum underlying int).
- Emitter: `SelectedIndex` + `EnumToIntConverter` → Picker on `#allStates` / `#selectedState`; Label uses `enumToIntIn:`.
