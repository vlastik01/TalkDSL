# Migration gap — AppShell

- **Category:** `Other`
- **Source:** `AppShell.xaml` (`Shell` / `FlyoutItem` routes)
- **Message:** Multi-page Shell navigation is not automatically wired in MVP.
- **Status:** Resolved (bundled TalkDSL catalog). Compose routes as a root `Flyout` MVU; set `Projects.st` `#entryClass`.

## Implemented Smalltalk

MAUI `Shell` / `FlyoutItem` → root `*App` with `#isFlyoutOpen`, `#route`, `#menuItems`, declarative `Flyout` + `ListView` pane, and a detail hub. Reuse `FlyoutChrome applyStatusBarForRoute:` when platform status-bar chrome already exists.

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

"In view:dispatch:"
^ Flyout new
    isOpen: (model at: #isFlyoutOpen);
    paneWidth: 280;
    onDismiss: [ dispatch value: #closeFlyout ];
    flyout: (VerticalStack new
        padding: 16;
        spacing: 12;
        add: (Label new text: 'Toolkit Features'; fontSize: 24; bold; yourself);
        add: (ListView new
            items: (model at: #menuItems);
            selectedItem: (model at: #route);
            onSelect: [ :item | dispatch value: #{ #type -> #selectMenuItem. #value -> item asString } ];
            yourself);
        yourself);
    detail: (VerticalStack new
        padding: 20;
        spacing: 12;
        add: (Button new text: 'Menu'; onTap: [ dispatch value: #toggleFlyout ]; yourself);
        add: (Label new text: ('Route: ' , (model at: #route) asString); fontSize: 20; yourself);
        yourself);
    yourself
```

## Host / emitter notes

- Prefer declarative `Flyout` over MAUI `Shell` handlers / `DependencyService`.
- Live Flyout stays Overlay + light-dismiss (`talkdsl-flyout.mdc`).
- Shell toolbar chrome: `Hamburger new` (not a filled Material glyph disc) + centered title.
- Material Icons Round flyout glyphs (`LooksOne`..`Looks4`, `Menu`, `Tab`, `WebAsset`) resolve in `TalkDSLMvuEmitter.ResolveMaterialIconLiteral`.
- Reference ports: `ShellFlyoutSample-TalkDSL` (FlyoutItems), `ShellMixedSample-TalkDSL` (Flyout + Tabs), `ShellTabBarSample-TalkDSL` (TabBar only, flyout disabled).
- Deep pages stay separate `*PageApp` classes — switch `#entryClass` to drill in.
- Menu titles ≈ `FlyoutItem Title`; keep MAUI `Route` strings in a helper or model if needed.
- When an inner sample/gallery page has buttons that drill into sibling `*PageApp` pages, store `#navigateTo` on the sample model and let the root shell consume it after `update:model:`:

```smalltalk
"In the inner sample update:model:"
#handleFooButtonClicked -> [
    | next |
    next := model at: #status putImmutable: 'Open FooPage'.
    next at: #navigateTo putImmutable: 'FooPage'
].

"In the shell/root app after forwarding sample msg:"
nav := sampleModel at: #navigateTo.
((nav == nil) ifTrue: [ '' ] ifFalse: [ nav asString ]) size > 0 ifTrue: [
    page := self classForSample: nav.
    next := model at: #sample putImmutable: nav.
    next := next at: #sampleModel putImmutable: page new init.
    ^ next
].
```
