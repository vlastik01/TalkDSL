# Migration gap — MyView

- **Category:** `Other`
- **Source:** MAUI custom `<MyView>` / LazyView samples
- **Message:** MAUI control <MyView> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog).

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

- Prefer declarative MVU in `LazyViewPageApp` over Platforms/*.st.
- Catalog symbol: `#todoGap` (also ` #todoGap` when subject matches).
