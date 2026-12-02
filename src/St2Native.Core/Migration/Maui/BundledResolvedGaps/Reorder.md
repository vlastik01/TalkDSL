# Migration gap — Reorder

- **Category:** `Other`
- **Source:** `SemanticOrderViewPage` accessibility order toggle
- **Status:** Resolved (bundled SmallSharp catalog).

## Implemented Smalltalk

```smalltalk
#reorder -> [
    | next |
    next := model at: #order putImmutable: #( 'Action' 'Title' 'Description' ).
    next at: #status putImmutable: 'Reordered for accessibility'
].

#resetOrder -> [
    | next |
    next := model at: #order putImmutable: #( 'Title' 'Description' 'Action' ).
    next at: #status putImmutable: 'Default order'
].
```
