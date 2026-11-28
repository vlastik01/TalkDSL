# Migration gap — SemanticOrderView

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/SemanticOrderView/SemanticOrderViewPage.xaml:15`
- **Message:** No SemanticOrderView widget in MVP; placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

MAUI reordering is not replicated on desktop; expose the **semantic** sequence as an explicit `VerticalStack` child list (view order = focus/tab order in LiveDesktop).

```smalltalk
"In view:dispatch:"
add: (VerticalStack new
    spacing: 12;
    add: (Button new text: 'First in semantic order'; yourself);
    add: (Button new text: 'Second in semantic order'; yourself);
    add: (Button new text: 'Third in semantic order'; yourself);
    yourself).
```

## Host / emitter notes

- Keep the “excluded” control **outside** the stack (as in the sample page).
- Platform screen readers may still follow visual tree; document limitation in page copy.

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/SemanticOrderView.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
