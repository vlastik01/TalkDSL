# Migration gap — UserStoppedTypingBehavior

- **Category:** `Behavior`
- **Source:** See SampleMAUI `MigrationGaps/UserStoppedTypingBehavior.md`
- **Message:** Hoisted #behavior_UserStoppedTypingBehavior
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In update:model:"
#behavior_UserStoppedTypingBehavior -> [
    | terms next |
    terms := (msg at: #value) asString.
    terms := (terms == nil) ifTrue: [ '' ] ifFalse: [ terms ].
    next := model at: #performedSearches putImmutable: ('Performed search for: ' , terms , String crlf , (model at: #performedSearches) asString).
    next at: #status putImmutable: 'User stopped typing'
].
```

## Host / emitter notes

- onChange dispatches search terms in #value.
