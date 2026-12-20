# Migration gap — IndicatorView

- **Category:** `Other`
- **Source:** MAUI `IndicatorView` linked to `CarouselView` (`IndicatorView="…"`, `MaximumVisible`, `Position`)
- **Message:** Migrated as three static dots; Position never tracked `#indicatorIndex`.
- **Status:** Resolved (bundled TalkDSL catalog + `TalkDSLMvuEmitter`).

## Implemented Smalltalk

```smalltalk
"In init — bind to the CarouselView ItemsSource (Animals for ControlGallery, Notifications for SmartHotel Home)"
#animals -> ('' mauiAnimals).
#indicatorIndex -> 0.
#selectedItem -> ''.

"Helpers — MaximumVisible 12; first dot = start, last = end"
visibleDotCount: / dotForPage:animals: / pageForDot:animals:

"In update:model:"
#selectCarouselItem -> [ … page → dotForPage: … #indicatorIndex … ].
#selectIndicator -> [ … from onCarouselPosition — update #indicatorIndex … ].
#swipeToIndicator -> [ ^ model withCmd: (Cmd swipe: #indicatorCarousel to: idx) ].

"In view:dispatch:"
add: (self indicatorCarousel: model dispatch: dispatch).  "animationKey: #indicatorCarousel"
add: (self indicatorDots: model dispatch: dispatch).     "dot onTap → #swipeToIndicator"
```

## Host / emitter notes

- 16 carousel cards, at most **12** dots (`carouselDotCount:`).
- Scroll progress `Offset / maxOffset` maps onto dots 0..11 (Live `ProportionalCarouselDotIndex`).
- Dot tap issues **`Cmd swipe: #indicatorCarousel to: idx`**; the host scrubs Offset on animation frames like a finger swipe; `onCarouselPosition:` → `#selectIndicator` updates the highlight (same path as a manual swipe).
- `#indicatorIndex` stores the **highlighted dot**, not the raw page index when Count > MaximumVisible.
