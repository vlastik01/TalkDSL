# Migration gap — CustomLazyView

- **Category:** `Other`
- **Source:** MAUI CommunityToolkit `LazyView` / `CustomLazyView`
- **Message:** No first-class LazyView widget in MVP; was a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `CustomLazyView_*` share subject.

## Implemented Smalltalk

Defer child content until `#hasLazyViewLoaded`; compose placeholder `Card` + button-driven load (mirrors `Load View Now`).

```smalltalk
"In init:"
^ #{
    #hasLazyViewLoaded -> false.
    #lazyChildTitle -> 'MyView content'.
    #status -> ''
}.

"In update:model:"
#todoGap -> [ model ].
#loadLazyView_Clicked -> [
    | next |
    next := model at: #hasLazyViewLoaded putImmutable: true.
    next at: #status putImmutable: 'CustomLazyView loaded'
].

"In view:dispatch:"
"Replace placeholder Label when (model at: #hasLazyViewLoaded) == false.
 When true, add Card + Label #(lazyChildTitle) instead of [Unsupported MAUI control: CustomLazyView]."
```

## Host / emitter notes

- Prefer MVU flag + composed `Card`/`VerticalStack` over native lazy host.
- No Platforms/*.st for lazy instantiation in samples.