# Migration gap — AppShell chrome hub

- **Category:** `Navigation`
- **Source:** `AppShell.xaml` with two or more `ShellContent` routes
- **Status:** Resolved
- **Message:** Multi-page Shell remigrates as one Flyout hub. `#entryClass` is the hub.

## Implemented Smalltalk

```smalltalk
#toggleFlyout -> [
    model at: #isFlyoutOpen putImmutable: (((model at: #isFlyoutOpen) == true) ifTrue: [ false ] ifFalse: [ true ])
].
#closeFlyout -> [
    model at: #isFlyoutOpen putImmutable: false
].
```

```smalltalk
^ Flyout new
    isOpen: ((model at: #isFlyoutOpen) == true);
    paneWidth: 320;
    onDismiss: [ dispatch value: #closeFlyout ];
    flyout: (self flyoutPane: model dispatch: dispatch);
    detail: (self detailHost: model dispatch: dispatch);
    yourself
```

## Host / emitter notes

- Live Flyout stays Overlay + light-dismiss (`talkdsl-flyout.mdc`).
- Toolbar uses `Hamburger new`.
- `Shell.SearchHandler` Placeholder becomes a `TextField searchBar`. Suggestions overlay the list; the list stays unfiltered (`ShowsResults`).
- Detail selection pushes a `{stem}details` route and the matching `*DetailPageApp` view.
