# Migration gap — CarouselView

- **Category:** `Other`
- **Source:** MAUI `CarouselView` / ItemsSource pages
- **Message:** Empty `#animals` / ListView stand-in left ControlGallery carousel unhooked.
- **Status:** Resolved (bundled TalkDSL catalog + `TalkDSLMvuEmitter` horizontal card ScrollView).

## Implemented Smalltalk

MAUI `CarouselView` with an `ItemTemplate` → horizontal `ScrollView` of cards via `animalCards:` / `animalCard:`. ControlGallery seeds with `'' mauiAnimals` (`AnimalData.All`).

```smalltalk
"In init"
#animals -> ('' mauiAnimals).
#selectedItem -> ''.

"In update:model:"
#selectCarouselItem -> [
    | next |
    next := model at: #selectedItem putImmutable: (msg at: #value) asString.
    next at: #status putImmutable: ('Selected ' , (msg at: #value) asString)
].

"In view:dispatch:"
add: (ScrollView new
    orientation: #horizontal;
    margin: '-20,0';
    add: (self animalCards: (model at: #animals) dispatch: dispatch);
    yourself).
```

Pages without an ItemTemplate still map to `ListView` string rows.

## Host / emitter notes

- `TalkDSLMvuEmitter.EmitTemplatedCollection` includes `CarouselView` (horizontal stack + `#selectCarouselItem` on tap).
- Interpreter / C# / Swift / Kotlin: `mauiAnimals` returns name/location/image/details dicts.
- Assets: `CopyMauiImageAssets` flattens `Resources/Images/Animals/*.png` into `Assets/`.
