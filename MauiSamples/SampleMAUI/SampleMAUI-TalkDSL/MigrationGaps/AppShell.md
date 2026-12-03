# Migration gap — AppShell

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/AppShell.xaml`
- **Message:** AppShell defines 10 ShellContent routes; multi-page Shell navigation is not automatically wired in MVP.
- **Summary:** Each ContentPage is emitted as its own SmalltalkMVUApp class; compose tabs/routes in a root MVU model. Pick a Gallery page in Projects.st #entryClass.
- **Status:** Resolved in `Shared/CommunityToolkitMauiSample.st` (`AppShellApp`) via declarative `Flyout` + route model; `Projects/Projects.st` `#entryClass` → `#AppShellApp`. No new Platforms/*.st (reuses existing `FlyoutChrome`).

## Implemented Smalltalk

MAUI `Shell` / `FlyoutItem` (10 routes) → root `AppShellApp` with `isFlyoutOpen` + `#route` / `#menuItems`, `ListView` flyout pane, and detail hub per title. Shell route ids preserved via `shellRouteForTitle:`.

```smalltalk
"In update:model:"
#todoGap -> [ model ].
#toggleFlyout -> [
    model at: #isFlyoutOpen putImmutable: ((model at: #isFlyoutOpen) ifTrue: [ false ] ifFalse: [ true ])
].
#closeFlyout -> [
    model at: #isFlyoutOpen putImmutable: false
].
#selectMenuItem -> [
    | next route |
    route := (msg at: #value) asString.
    FlyoutChrome applyStatusBarForRoute: route.
    next := model.
    next := next at: #route putImmutable: route.
    next := next at: #isFlyoutOpen putImmutable: false.
    next
].

"In view:dispatch: (Flyout root)"
^ Flyout new
    isOpen: (model at: #isFlyoutOpen);
    paneWidth: 280;
    onDismiss: [ dispatch value: #closeFlyout ];
    flyout: (... ListView items: menuItems ...);
    detail: (... route hub ...);
    yourself
```

## Host / emitter notes

- Prefer declarative `Flyout` (`isOpen:` / `flyout:` / `detail:`) over MAUI `Shell` handlers.
- Menu titles match `FlyoutItem Title`; MAUI `Route` strings live in `shellRouteForTitle:`.
- Deep pages remain separate `*PageApp` classes — switch `Projects.st` `#entryClass` when drilling into one gallery page.
- Existing `FlyoutChrome applyStatusBarForRoute:` + Platforms/*.st cover status-bar chrome.

## Platforms / interop

None new. Reuse `FlyoutChrome` platform overrides already emitted for this sample.
