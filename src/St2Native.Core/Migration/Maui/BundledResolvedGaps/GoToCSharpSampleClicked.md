# Migration gap — GoToCSharpSampleClicked

- **Category:** `Other`
- **Source:** `ExpanderPage` sample drill-in button
- **Message:** Imperative sample navigation button not wired in MVP.
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
"In init:"
^ #{
    #status -> ''.
    #navigateTo -> ''
}.

"In update:model:"
#goToCSharpSampleClicked -> [
    | next |
    next := model at: #status putImmutable: 'Open Expander C# sample'.
    next at: #navigateTo putImmutable: 'ExpanderCSharp'
].
```

## Host / emitter notes

- For gallery/sample drill-in, prefer `#navigateTo` + shell replacement over imperative MAUI navigation services.
