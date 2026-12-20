# Migration gap — Person entry commands

- **Category:** `Other`
- **Source:** `PersonCollectionViewModel` New / Submit / Cancel
- **Status:** Resolved
- **Message:** New opens an empty person, Submit appends it, Cancel discards it.

## Implemented Smalltalk

```smalltalk
#new -> [
    | next |
    next := model at: #personEdit putImmutable: #{ #name -> ''. #age -> 0. #skills -> '' }.
    next := next at: #name putImmutable: ''.
    next := next at: #age putImmutable: 0.
    next := next at: #skills putImmutable: ''.
    next at: #isEditing putImmutable: true
].
#submit -> [
    | next |
    next := model at: #persons putImmutable: ((model at: #persons) addImmutable: #{ #name -> (model at: #name). #age -> (model at: #age). #skills -> (model at: #skills) }).
    next := next at: #personEdit putImmutable: nil.
    next at: #isEditing putImmutable: false
].
#cancel -> [
    | next |
    next := model at: #personEdit putImmutable: nil.
    next at: #isEditing putImmutable: false
]
```

## Host / emitter notes

- `PropertyChanged` subscribe/unsubscribe and `RefreshCanExecutes` are no-ops.
- New is enabled when `#isEditing` is false. Cancel is enabled while editing. Submit needs a name longer than 1 and age greater than 0.
- The form grid `IsEnabled` binds to `#isEditing` as `enabled:`.
- Submitted rows show `Name, age N`. An empty list shows the EmptyView caption.
