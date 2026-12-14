# Migration gap — SearchBar

- **Category:** `Other`
- **Source:** MAUI `SearchBar` on behavior samples
- **Message:** No first-class `SearchBar` widget; placeholder Label emitted.
- **Status:** Resolved (bundled TalkDSL catalog). Sibling `SearchBar_*` share subject.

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
    model at: #performedSearches putImmutable: ('Performed search for: ' , terms)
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

- Optional: `#behavior_UserStoppedTypingBehavior` debounce via `Cmd` delay; compose with `TextField` only in MVP.
- `searchBar` host chrome includes a trailing Clear (×) when text is present (see also `SearchBarPropertySearch.md`).