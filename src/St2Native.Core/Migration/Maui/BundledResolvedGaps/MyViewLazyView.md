# Migration gap — MyViewLazyView

- **Category:** `Other`
- **Source:** MAUI `MyViewLazyView` / CommunityToolkit LazyView
- **Message:** No lazy host widget in MVP; placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `MyViewLazyView_*` share subject.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#todoGap -> [
    model at: #hasLazyViewLoaded putImmutable: 'true'
].
#loadLazyView_Clicked -> [
    model at: #hasLazyViewLoaded putImmutable: 'loaded on demand'
].

"In view:dispatch:"
"Replace placeholder with Card when (model at: #hasLazyViewLoaded) asString ~= ''."
add: (Card new
    padding: 12;
    add: (Label new text: 'MyView (lazy)'; alignment: #center; yourself);
    yourself).
```

## Host / emitter notes

- Defer heavy subtree until `#loadLazyView_Clicked` or page init sets `#hasLazyViewLoaded`.
- Prefer conditional `view:dispatch:` over platform lazy loaders.