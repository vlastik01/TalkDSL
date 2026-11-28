# Migration gap — DrawingView

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/DrawingViewPage.xaml:74`
- **Message:** MAUI control <DrawingView> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `DrawingViewPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

Card canvas + `#lines` `ListView` (see `AddNewLineCommand` catalog).

```smalltalk
"In update:model:"
#todoGap -> [ model ].

"In view:dispatch:"
add: (Card new
    width: 200;
    height: 200;
    backgroundColor: '#FFFFFF';
    borderColor: '#9E9E9E';
    padding: 4;
    add: (Label new text: 'Draw here (MVP)'; alignment: #center; color: '#757575'; yourself);
    yourself);
add: (ListView new items: (model at: #lines); spacing: 8; yourself);
```

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/DrawingView.md`).
