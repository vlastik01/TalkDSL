# Migration gap — NuGet:Acr.UserDialogs

- **Category:** `NuGet`
- **Source:** `*.csproj` PackageReference Acr.UserDialogs
- **Message:** External NuGet package 'Acr.UserDialogs' is not automatically migrated.
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

Alerts, action sheets, toasts and loading spinners become model state: a `#status` / `#popup…` key rendered by the page (Label or `ModalLayer` card), and `IsBusy` → `ActivityIndicator running:`. No dialog service or native plugin is linked.

## Host / emitter notes

- `UserDialogs.Instance.ShowLoading` / `HideLoading` map to the page's `#isBusy`.
- Single-choice action sheets with one option are dropped (the option runs directly); longer lists need a hand-written picker page.
- Subject must stay `NuGet:Acr.UserDialogs` so `MatchesResolved` demotes the migrate diagnostic.
