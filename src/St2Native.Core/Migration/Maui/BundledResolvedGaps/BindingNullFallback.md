# Migration gap — BindingNullFallback

- **Category:** `Other`
- **Source:** MAUI `TargetNullValue` / `FallbackValue` and CollectionView `SelectionChanged`
- **Message:** Null `Location` / `ImageUrl` stayed blank, constructor lists stayed empty, and selection did not push details.
- **Status:** Resolved (bundled TalkDSL catalog + scanner seeds + `TalkDSLMvuEmitter` fallbacks).

## Implemented Smalltalk

ViewModel constructor `Add(new Monkey { ... })` seeds the list. A null or empty bound value shows the resolved `TargetNullValue` / `FallbackValue`. Selection copies the row and pushes the details page.

```smalltalk
"In init"
#monkeys -> #( #{ #name -> 'Baboon'. #location -> 'Africa & Asia'. #imageUrl -> 'monkey_face.png' } ).

"In update:model:"
#collectionViewSelectionChanged -> [
    | next item |
    item := msg at: #value.
    next := model.
    next := next at: #name putImmutable: (item at: #name).
    next := next at: #location putImmutable: (item at: #location).
    next := next at: #imageUrl putImmutable: (item at: #imageUrl).
    | stack |
    stack := next at: #stack.
    NavStackChrome withNav: #push model: (next at: #stack putImmutable: (stack addImmutable: #monkeyDetails))
].

"In view:dispatch:"
text: ((((model at: #location) == nil) or: [ (((model at: #location) asString) size) = 0 ]) ifTrue: [ 'Location unknown' ] ifFalse: [ (model at: #location) asString ]).
```
