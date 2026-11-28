# Migration gap — SearchBar

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/UserStoppedTypingBehaviorPage.xaml:68`
- **Message:** MAUI control <SearchBar> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled catalog `BundledResolvedGaps/SearchBar.md`; apply in Shared `CommunityToolkitMauiSample.st` — `UserStoppedTypingBehaviorPageApp` (`#search` / `#setSearchQuery`)). Sibling `SearchBar_*` gaps share subject.

## Implemented Smalltalk

`SearchBar` → `TextField` with search placeholder + `#searchQuery` / `#search` command (`UserStoppedTypingBehaviorPageApp`).

```smalltalk
"In init"
#searchQuery -> ''.
#performedSearches -> ''.

"In update:model:"
#setSearchQuery -> [
    model at: #searchQuery putImmutable: (msg at: #value) asString
].
#search -> [
    | terms |
    terms := (model at: #searchQuery) asString.
    model at: #performedSearches putImmutable: ('Performed search for ''' , terms , '''')
].

"In view:dispatch:"
add: (TextField new
    placeholder: 'Search';
    text: (model at: #searchQuery) asString;
    onChange: [ :val | dispatch value: #{ #type -> #setSearchQuery. #value -> val } ];
    onSubmit: [ dispatch value: #search ];
    yourself);
```

## Host / emitter notes

- Prefer declarative MVU patterns from bundled catalog over Platforms/*.st and `smallsharp.interop.json`.
- Copy resolved pattern from `~/.smallsharp/maui-resolved-gaps/SearchBar.md` when remigrating other projects.
