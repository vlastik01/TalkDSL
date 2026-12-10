# Recipe category chrome

- **Status:** Resolved — emitter writes MAUI category-button and SearchBar chrome onto TalkDSL widgets.

## Props

- `contentLayout: #top` — MAUI `Button.ContentLayout` `Top` stacks `ImageSource` above the caption
- `contentSpacing:` — the spacing half of `ContentLayout` (`Top,0` → `0`)
- `minimumWidth:` — `MinimumWidthRequest` (category tiles stay at least 150 wide and may grow)
- `searchBar` — `SearchBar` becomes a `TextField` with rounded chrome and a leading magnifier
- `placeholderColor:` — SearchBar `PlaceholderColor`
- `fontSize:` / `bold` — caption size and weight apply when the button also has an image
