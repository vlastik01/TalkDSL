# Migration gap — HandleAddButtonClicked

- **Category:** `Other`
- **Source:** `UniformItemsLayoutPage` Add Color Box button
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#handleAddButtonClicked -> [
    | next |
    next := model at: #colorBoxes putImmutable: ((model at: #colorBoxes) addImmutable: '#FFA500').
    next at: #status putImmutable: ('Color boxes: ' , ((next at: #colorBoxes) size) asString)
].
```
