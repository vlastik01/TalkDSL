# Migration gap — MonkeySelected

- **Category:** `Other`
- **Source:** See SampleMAUI `MigrationGaps/MonkeySelected.md`
- **Message:** Complex conditional DisplayAlert on monkey
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#monkeySelected -> [
    | monkey |
    monkey := (msg at: #value) asString.
    monkey := (monkey == nil) ifTrue: [ '' ] ifFalse: [ monkey ].
    (monkey == '')
        ifTrue: [ model at: #status putImmutable: 'No monkey selected' ]
        ifFalse: [ model at: #status putImmutable: ('Selected monkey: ' , monkey) ]
].
```

## Host / emitter notes

- Branch on empty #value string.
