# Migration gap — ContentView

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Behaviors/TouchBehavior/TouchBehaviorPage.xaml:60`
- **Message:** No first-class ContentView widget in MVP; was a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `ContentView_*` gaps share subject.

## Implemented Smalltalk

MAUI `ContentView` is a single-child container with optional touch routing. SmallSharp composes the child inside `Card` or `VerticalStack` (same padding/background as the XAML parent).

```smalltalk
"In view:dispatch: — substitute placeholder Label:"
add: (Card new
    padding: 0;
    backgroundColor: #transparent;
    add: (VerticalStack new
        spacing: 0;
        add: (Label new text: 'Child content'; yourself);
        yourself);
    yourself).
```

## Host / emitter notes

- Prefer `Card` / `VerticalStack` over a custom `ContentView` widget or Platforms/*.st.
- Wire `TouchBehavior` via `onTap:` on the composed stack when behaviors were hoisted to MVU messages.

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/ContentView.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
