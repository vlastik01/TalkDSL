# Migration gap — ItemTapped

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/ItemTapped.md`
- **Message:** ArgumentNullException.ThrowIfNull(person)
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#itemTapped -> [
    | next name |
    name := (msg at: #value) asString.
    name := (name == nil) ifTrue: [ '' ] ifFalse: [ name ].
    next := (name == '')
        ifTrue: [ model at: #status putImmutable: 'Item Tapped (no item)' ]
        ifFalse: [
            | n |
            n := model at: #itemSelected putImmutable: name.
            n at: #status putImmutable: ('Item Tapped: ' , name , ' — Ok')
        ].
    next
].
```

## Host / emitter notes

- Pass row via #value on #itemTapped.
