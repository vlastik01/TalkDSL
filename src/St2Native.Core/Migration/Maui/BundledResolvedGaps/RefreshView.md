# Migration gap — RefreshView

- **Category:** `Other`
- **Source:** MAUI `RefreshView` (`IsRefreshing`, `Command`) wrapping a `ScrollView` / `FlexLayout`
- **Message:** MAUI RefreshView pull-to-refresh + FlexLayout color cards (50 items; +50 on refresh).
- **Status:** Resolved (bundled TalkDSL catalog + Live `RefreshView` host).

## Implemented Smalltalk

```smalltalk
#refresh -> [
    | next |
    (((model at: #isRefreshing) == true) ifTrue: [ ^ model ]).
    next := model at: #isRefreshing putImmutable: true.
    ^ next withCmd: (Cmd delay: 2000 msg: #{ #type -> #refreshDone })
].
#refreshDone -> [
    | items start added next n |
    items := (model at: #items) ifNil: [ #( ) ].
    start := (model at: #nextItemNumber) ifNil: [ ((items size) + 1) ].
    added := self makeItems: 50 startingAt: start.
    items := added inject: items into: [ :acc :item | acc addImmutable: item ].
    n := start + 50.
    next := model at: #items putImmutable: items.
    next := next at: #nextItemNumber putImmutable: n.
    next at: #isRefreshing putImmutable: false
].
```

Helpers remigrated by `TalkDSLMvuEmitter` (`HasRefreshViewDemo`): `palette` / `makeItems:startingAt:` / `refreshItemCard:` / `refreshItemsWrap:`.

View shape:

```smalltalk
RefreshView new
  isRefreshing: ((model at: #isRefreshing) == true);
  onRefresh: [ dispatch value: #{ #type -> #refresh } ];
  add: (ScrollView new add: (self refreshItemsWrap: model); yourself);
  yourself.
```

## Host / emitter notes

- **HOST_PARITY: RefreshViewPointerPull** — Live `WireRefreshPull` is **pointer drag only** (no `PointerWheelChanged`; flings were false-firing). Swift `.refreshable`. Kotlin `PullToRefreshBox`.
- Remigrate: hoister wires `onRefresh:` + `#isRefreshing`; emitter emits `RefreshView` + wrap cards.
- Do **not** invent a “Refresh items” button — MAUI is pull-only.
