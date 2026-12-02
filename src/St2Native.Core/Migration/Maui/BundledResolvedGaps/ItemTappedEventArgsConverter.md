# Migration gap — ItemTappedEventArgsConverter

- **Category:** `Other`
- **Source:** `ItemTappedEventArgsConverterPage` ListView + EventToCommandBehavior ItemTapped
- **Message:** Empty `#items`; tap dispatched without row value; no alert/status.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#items -> #( 'John Doe' 'Jane Doe' 'Joe Doe' ).
#status -> ''.

#itemTapped -> [
    | next name |
    name := (msg at: #value) asString.
    name := (name == nil) ifTrue: [ '' ] ifFalse: [ name ].
    next := (name == '')
        ifTrue: [ model at: #status putImmutable: 'Item Tapped (no item)' ]
        ifFalse: [
            | n |
            n := model at: #itemSelected putImmutable: nil.
            n at: #status putImmutable: ('Item Tapped: ' , name , ' — Ok')
        ].
    next
].

add: (ListView new
    items: (model at: #items);
    onSelect: [ :item | dispatch value: #{ #type -> #itemTapped. #value -> item asString } ];
    yourself).
```

## Host / emitter notes

- Hoister maps `ItemTapped` → `onSelect:` (passes row).
- VM `Person(id, "Name")` collection seeds extract the Name string.
- DisplayAlert → `#status` label (Live Desktop).
