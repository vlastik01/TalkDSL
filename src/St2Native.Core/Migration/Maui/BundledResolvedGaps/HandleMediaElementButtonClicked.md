# Migration gap — HandleMediaElementButtonClicked

- **Category:** `Other`
- **Source:** `MediaElementsPage` gallery navigation button
- **Message:** Imperative page navigation from a sample chooser page is not automatically wired in MVP.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `HandleMediaElement*ButtonClicked` handlers share the same pattern.

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #status -> ''.
    #navigateTo -> ''
}.

"In update:model:"
#handleMediaElementButtonClicked -> [
    | next |
    next := model at: #status putImmutable: 'Open MediaElement'.
    next at: #navigateTo putImmutable: 'MediaElement'
].
```

## Host / emitter notes

- Prefer model-driven navigation (`#navigateTo`) over imperative `Navigation.PushAsync`.
- The root shell should turn the target string into `classForSample:` and fresh `init`.
