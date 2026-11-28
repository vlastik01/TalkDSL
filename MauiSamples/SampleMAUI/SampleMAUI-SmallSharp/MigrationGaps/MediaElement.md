# Migration gap — MediaElement

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/MediaElement/MediaElementFromStreamPage.xaml:30`
- **Message:** No native media host in MVP; placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog). Sibling `MediaElement_*` share subject.

## Implemented Smalltalk

Chrome: title `Label` + transport `Button`s (`#playClicked`, `#pauseClicked`, `#stopClicked`). Store `#position`, `#duration`, `#shouldMute` in model. DataTemplate rows use string titles in `ListView` until a media host exists.

```smalltalk
"In init:"
^ #{
    #position -> '0:00'.
    #duration -> '0:00'.
    #shouldShowPlaybackControls -> true.
    #status -> ''
}.

"In view:dispatch:"
add: (Card new
    padding: 12;
    add: (VerticalStack new
        add: (Label new text: 'Media (source bound in MVU)'; alignment: #center; yourself);
        add: (HorizontalStack new
            add: (Button new text: 'Play'; onTap: [ dispatch value: #playClicked ]; yourself);
            add: (Button new text: 'Pause'; onTap: [ dispatch value: #pauseClicked ]; yourself);
            yourself);
        yourself);
    yourself).
```

## Host / emitter notes

- Prefer declarative chrome over Platforms/*.st.
- CarouselView/CollectionView templates: string row per item (see `CarouselView.md`).

## Agent prompt (paste into Cursor)

Resolved — see `BundledResolvedGaps/MediaElement.md` in TalkDSL for the canonical pattern. Do not re-edit Shared/*.st in parallel batches.
