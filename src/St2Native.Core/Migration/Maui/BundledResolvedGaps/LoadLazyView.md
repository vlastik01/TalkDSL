# Migration gap — LoadLazyView

- **Category:** `Other`
- **Source:** `LazyViewPage` Load View Now
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#loadLazyView_Clicked -> [
    ((model
        at: #userLazyViewLoaded putImmutable: true)
        at: #hasLazyViewLoaded putImmutable: true)
        at: #status putImmutable: 'Lazy view loaded'
].
```
