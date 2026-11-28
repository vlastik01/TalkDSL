# Migration gap — UserStoppedTypingBehavior

- **Category:** `Behavior`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/UserStoppedTypingBehaviorPage.xaml:72`
- **Message:** Custom Behavior 'UserStoppedTypingBehavior' on <SearchBar> was hoisted to ViewModel stub #behavior_UserStoppedTypingBehavior.
- **Summary:** Port platform drawing/handlers into Platforms/*.st or smallsharp.interop.json.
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

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Behavior).
Source: /Users/vlastik01/FabulousProjects/SampleMAUI/Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/UserStoppedTypingBehaviorPage.xaml:72
MAUI type: UserStoppedTypingBehavior on <SearchBar>
Suggested message: #behavior_UserStoppedTypingBehavior
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

