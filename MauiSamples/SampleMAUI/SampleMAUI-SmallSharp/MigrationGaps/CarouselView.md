# Migration gap — CarouselView

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/MediaElement/MediaElementCarouselViewPage.xaml:20`
- **Message:** MAUI control <CarouselView> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`MediaElementCarouselViewPageApp`) via declarative `Card` + `ListView` (seeded `#itemSource`, `#selectedItem`). Sibling `CarouselView_2.md` shares subject. Emitter maps `CarouselView` → `ListView`.

## Implemented Smalltalk

MAUI `CarouselView` + `ItemTemplate` (MediaElement + Name) → dark `Card` with `ListView` of media titles. Peek/snap and in-row MediaElement deferred.

```smalltalk
"In update:model:"
#todoGap -> [ model ].
#selectCarouselItem -> [
    | next |
    next := model at: #selectedItem putImmutable: (msg at: #value) asString.
    next at: #status putImmutable: ('Selected ' , (msg at: #value) asString)
].

"In view:dispatch: (replaces placeholder Label)"
add: (Card new
    backgroundColor: '#1C1C1E';
    cornerRadius: 4;
    padding: 5;
    height: 275;
    add: (VerticalStack new
        spacing: 6;
        add: (ListView new
            items: (model at: #itemSource);
            selectedItem: (model at: #selectedItem);
            spacing: 8;
            onSelect: [ :item | dispatch value: #{ #type -> #selectCarouselItem. #value -> item asString } ];
            yourself);
        add: (Label new text: (model at: #selectedItem) asString; alignment: #center; fontSize: 18; bold; color: '#FFFFFF'; yourself);
        yourself);
    yourself);
```

## Host / emitter notes

- Prefer `ListView` / `Card` over a custom carousel host.
- Seed `#itemSource` with display strings (e.g. video titles); MediaElement playback is a separate gap.
- No Platforms/*.st for carousel chrome.

## Platforms / interop

None for this sample.
