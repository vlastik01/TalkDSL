# Migration gap — Search

- **Category:** `Other`
- **Source:** `UserStoppedTypingBehaviorViewModel.Search`
- **Message:** Unsupported `PerformedSearches +=` string build.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `Search_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#search -> [
    | next terms line |
    terms := (msg at: #value) ifNil: [ '' ] ifNotNil: [ (msg at: #value) asString ].
    line := 'Performed search for: ' , terms.
    next := model at: #performedSearches putImmutable: line , ' ' , (model at: #performedSearches) asString.
    next at: #status putImmutable: line
].
```

## Host / emitter notes

- Debounced `TextField` `onChange:` → `#behavior_UserStoppedTypingBehavior` then delayed `#search` with `#value` (`Cmd delay:key:msg:`).
- Prefer append log in `#performedSearches` over native behavior.