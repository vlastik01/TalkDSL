# Migration gap — MyView

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/LazyView/LazyViewPage.xaml:45`
- **Message:** MAUI control <MyView> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Documented for `LazyViewPageApp` — Shared merge deferred (batch collision guard).

## Implemented Smalltalk

Lazy placeholder `Card` until real view loads.

```smalltalk
"In update:model:"
#loadLazyView_Clicked -> [
    model at: #hasLazyViewLoaded putImmutable: 'MyView loaded (declarative)'
].
#todoGap -> [ model ].

"In view:dispatch:"
add: (Card new
    padding: 16;
    backgroundColor: '#F5F5F5';
    add: (Label new text: (model at: #hasLazyViewLoaded) asString; alignment: #center; yourself);
    yourself);
```

## Host / emitter notes

- Prefer declarative widget props / MVU over Platforms/*.st.
- Apply via remigrate `ApplyCatalogImplementations` or hand-merge into Shared.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Resolved in batch-4 catalog (`BundledResolvedGaps/MyView.md`).
