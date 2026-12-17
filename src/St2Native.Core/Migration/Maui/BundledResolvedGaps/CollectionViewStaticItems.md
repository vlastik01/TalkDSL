# Migration gap — CollectionView static items

- **Category:** `Other`
- **Source:** `CollectionView.ItemsSource` `x:Array`
- **Status:** Resolved
- **Message:** Literal array rows seed the TalkDSL list.

## Implemented Smalltalk

`MauiXamlParser` reads `<x:Array>` children. A CollectionView with an `ItemTemplate` seeds item dictionaries. A CollectionView with no template seeds each object's `Name`, matching MAUI `ToString()`.

```smalltalk
#items -> #( 'Steve' 'John' 'Tom' )
```

```smalltalk
#items -> #( #{ #age -> 21. #location -> 'USA'. #name -> 'Steve' } )
```

## Host / emitter notes

- `x:Array` attributes `Name`, `Age`, and `Location` become camelCase item keys.
- Untemplated CollectionView rows stay `ListView items:` of those names.
