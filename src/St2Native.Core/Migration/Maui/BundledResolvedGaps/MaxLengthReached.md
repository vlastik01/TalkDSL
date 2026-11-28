# Migration gap — MaxLengthReached

- **Category:** `Other`
- **Source:** `MaxLengthReachedBehaviorViewModel` command body
- **Message:** Unsupported string concatenate / `CommandExecutionText +=`.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `MaxLengthReached_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#maxLengthReached -> [
    | next line text |
    text := (msg at: #value) ifNil: [ '' ] ifNotNil: [ (msg at: #value) asString ].
    line := 'MaxLength reached with value: ''', text, '''.'.
    next := model at: #commandExecutionText putImmutable: line , ' ' , (model at: #commandExecutionText) asString.
    next at: #status putImmutable: 'MaxLengthReached'
].
#behavior_MaxLengthReachedBehavior -> [
    model at: #status putImmutable: 'MaxLengthReached (use TextField maxLength + #maxLengthReached)'
].
```

## Host / emitter notes

- Wire `TextField` `maxLength:` + `onChange:` when length equals max → `#maxLengthReached`.
- Prefer append log in MVU over native behavior host.