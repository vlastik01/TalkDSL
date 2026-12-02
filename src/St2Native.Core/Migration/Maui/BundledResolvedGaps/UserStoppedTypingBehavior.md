# Migration gap — UserStoppedTypingBehavior

- **Category:** `Behavior`
- **Source:** MAUI `UserStoppedTypingBehavior` on `SearchBar` / `Entry`
- **Message:** Hoisted `#behavior_UserStoppedTypingBehavior`
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Debounce with `Cmd cancel:` + `Cmd delay:key:msg:` (MAUI `StoppedTypingTimeThreshold`); require `#minimumLength`; then `#search` appends `Performed search for: …`.

```smalltalk
"In update:model:"
#behavior_UserStoppedTypingBehavior -> [
    | text next ms minLen |
    text := (msg at: #value) asString.
    next := model at: #searchQuery putImmutable: text.
    minLen := (model at: #minimumLength) asString asInteger.
    (minLen < 0) ifTrue: [ minLen := 0 ].
    (text size < minLen) ifTrue: [
        ^ next withCmd: (Cmd cancel: #stoppedTyping)
    ].
    ms := (model at: #timeThresholdMs) asString asInteger.
    (ms < 0) ifTrue: [ ms := 1000 ].
    next withCmd: (Cmd batch: #(
        (Cmd cancel: #stoppedTyping)
        (Cmd delay: ms key: #stoppedTyping msg: #{ #type -> #sampleMsg. #msg -> #{ #type -> #search. #value -> text } })
    ))
].
#search -> [
    | terms line next |
    terms := (msg at: #value) asString.
    line := 'Performed search for: ' , terms.
    next := model at: #performedSearches putImmutable: (line , '
' , (model at: #performedSearches) asString).
    next at: #status putImmutable: line
].

"In view:dispatch:"
add: (TextField new
    text: (model at: #searchQuery) asString;
    placeholder: 'Start searching...';
    onChange: [ :val | dispatch value: #{ #type -> #behavior_UserStoppedTypingBehavior. #value -> val } ];
    yourself).
```

## Host / emitter notes

- AppShell must forward `#sampleMsg` delays into the sample `update:model:`.
- `ShouldDismissKeyboardAutomatically` is optional on desktop Live (no soft keyboard).
