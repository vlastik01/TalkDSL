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
#swipeToIndicator -> [ next := model at: #indicatorIndex putImmutable: idx. ^ next withCmd: (Cmd swipe: #indicatorCarousel to: idx) ].

"In view:dispatch:"
add: (self indicatorCarousel: model dispatch: dispatch).  "animationKey: #indicatorCarousel"
add: (self indicatorDots: model dispatch: dispatch).     "dot onTap → #swipeToIndicator"
```

## Host / emitter notes

- Each carousel page is one viewport wide (MAUI CarouselView). Live `FitCarouselPagesToViewport`; Kotlin pager `Box(Modifier.width(pageWidth))`.
- After a finger swipe, the host snaps the nearest page so its left edge sits on the carousel window's left edge. The carousel does not rest between pages.
- When dot count equals page count (SmartHotel Home: 4 notifications), the nearest page is the highlighted dot, so scrolling lights 0, 1, 2, then 3.
- 16 carousel cards still use at most **12** dots (`carouselDotCount:`). Fewer dots than pages map first=start and last=end.
- Dot tap sets `#indicatorIndex` so the tapped dot highlights immediately, and issues **`Cmd swipe: #indicatorCarousel to: idx`**. The host animates Offset from the page that is showing; it does not hard-snap on the position change. Live patches a nested Flyout in place so the carousel ScrollViewer stays mounted. If the pager is rebuilt, the host restores the previous Offset and animates to the tapped page.
- Indicator dots keep a stable `pageKey: #indicatorDots` so a highlight change patches Card fills in place. A pageKey that includes the highlight rebuilds the tree and jumps the carousel.
- `#indicatorIndex` stores the **highlighted dot**, not the raw page index when Count > MaximumVisible.
