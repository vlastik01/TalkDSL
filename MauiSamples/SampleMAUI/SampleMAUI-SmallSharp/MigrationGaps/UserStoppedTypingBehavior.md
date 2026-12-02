# Migration gap — UserStoppedTypingBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/UserStoppedTypingBehaviorPage.xaml:72`
- **Message:** Custom Behavior 'UserStoppedTypingBehavior' on <SearchBar> was hoisted to ViewModel stub #behavior_UserStoppedTypingBehavior.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

Debounce via `Cmd cancel:` + delay (`StoppedTypingTimeThreshold`), then append `Performed search for: …`.

```smalltalk
#behavior_UserStoppedTypingBehavior -> [
    | text next ms minLen |
    text := (msg at: #value) asString.
    next := model at: #searchQuery putImmutable: text.
    minLen := (model at: #minimumLength) asString asInteger.
    (text size < minLen) ifTrue: [ ^ next withCmd: (Cmd cancel: #stoppedTyping) ].
    ms := (model at: #timeThresholdMs) asString asInteger.
    next withCmd: (Cmd batch: #(
        (Cmd cancel: #stoppedTyping)
        (Cmd delay: ms key: #stoppedTyping msg: #{ #type -> #sampleMsg. #msg -> #{ #type -> #search. #value -> text } })
    ))
].
```

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/UserStoppedTypingBehavior.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
