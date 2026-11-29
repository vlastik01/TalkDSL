# Migration gap — HandleAvatarViewBindablePropertiesButtonClicked

- **Category:** `Other`
- **Source:** `AvatarViewsPage` gallery navigation button
- **Message:** Imperative page navigation from a sample gallery button is not automatically wired in MVP.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `HandleAvatarView*ButtonClicked` handlers share the same pattern.

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #status -> ''.
    #navigateTo -> ''
}.

"In update:model:"
#handleAvatarViewBindablePropertiesButtonClicked -> [
    | next |
    next := model at: #status putImmutable: 'Open AvatarViewBindableProperties'.
    next at: #navigateTo putImmutable: 'AvatarViewBindableProperties'
].
```

## Host / emitter notes

- Let the outer shell/root app consume `#navigateTo` and replace `#sample` / `#sampleModel`.
- This keeps button navigation declarative and reusable across gallery pages.
