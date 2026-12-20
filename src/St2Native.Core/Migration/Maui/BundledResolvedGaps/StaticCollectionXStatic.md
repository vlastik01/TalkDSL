# Migration gap — x:Static collection ItemsSource

- **Category:** `Other`
- **Source:** `CollectionView ItemsSource="{x:Static data:CatData.Cats}"`
- **Status:** Resolved
- **Message:** Static C# lists seed TalkDSL item dictionaries.

## Implemented Smalltalk

`MauiProjectScanner` reads `{x:Static Type.Property}` and harvests `Property.Add(new Item { Name = ... })` rows from `Type.cs`.

```smalltalk
#items -> #( #{ #imageUrl -> 'cat.png'. #location -> 'Ethiopia'. #name -> 'Abyssinian' } )
```

## Host / emitter notes

- NamedColor.All still uses `mauiNamedColorCatalog`.
- Templated rows keep dictionaries; an untemplated list seeds display names.
