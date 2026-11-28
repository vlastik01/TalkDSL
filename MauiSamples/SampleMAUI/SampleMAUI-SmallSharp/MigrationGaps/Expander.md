# Migration gap — Expander

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/Expander/ExpanderPage.xaml:20`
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

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/Expander.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
