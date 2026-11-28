# Migration gap — Search

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/ViewModels/Behaviors/UserStoppedTypingBehaviorViewModel.cs:1`
- **Message:** Unsupported C# statement: `PerformedSearches = $"Performed search for '{searchTerms}'." + Environment.NewLine + PerformedSea...`
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: Search"
"Unsupported C# statement: `PerformedSearches = $"Performed search for '{searchTerms}'." + Environment.NewLine + PerformedSea...`"
^ model
```

## Host / emitter notes

Implement this transition manually in update:model: or wire a native service via smallsharp.interop.json.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#search -> [
    | next terms line |
    terms := (msg at: #value) ifNil: [ '' ] ifNotNil: [ (msg at: #value) asString ].
    line := 'Performed search for ''', terms, '''.'.
    next := model at: #performedSearches putImmutable: line , ' ' , (model at: #performedSearches) asString.
    next at: #status putImmutable: line
].
```

