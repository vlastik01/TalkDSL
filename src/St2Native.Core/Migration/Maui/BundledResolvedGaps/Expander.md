# Migration gap — Expander

- **Category:** `Other`
- **Source:** MAUI `Expander` (Header / Content)
- **Message:** No Expander widget in MVP; placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `Expander_*` share subject.

## Implemented Smalltalk

Use `#isExpanded` (or per-id keys) and a header `Button` that dispatches `#toggleExpander`. Show `Content` inside a nested stack only when expanded.

```smalltalk
"In update:model:"
#toggleExpander -> [
    model at: #isExpanded putImmutable: ((model at: #isExpanded) == true) not
].

"In view:dispatch:"
add: (Button new
    text: ((model at: #isExpanded) == true) ifTrue: [ '▼ Header' ] ifFalse: [ '▶ Header' ];
    onTap: [ dispatch value: #toggleExpander ];
    yourself).
((model at: #isExpanded) == true) ifTrue: [
    add: (VerticalStack new add: (Label new text: 'Expanded content'; yourself); yourself)
].
```

## Host / emitter notes

- Prefer header button + conditional children over Platforms/*.st.
- CollectionView rows: one expander state key per item id when needed.