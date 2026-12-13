# Migration gap — NavigationPage PushAsync / PopAsync

- **Category:** `Navigation`
- **Source:** MAUI `Navigation.PushAsync` / `PopAsync` / `PopToRootAsync`
- **Status:** Resolved
- **Message:** Hierarchical stack in `#stack`; push/pop animate like Flyout chrome (320ms CubicEaseOut slide).

## Implemented Smalltalk

Copy **`Shared/NavStackChrome.st`** + **`Shared/Anim.st`** (see `BundledResolvedGaps/NavStackChrome.md` and `Anim.md`). Keep `#stack` in the app model.

```smalltalk
#pushPage2 -> [
    NavStackChrome withNav: #push model: (model at: #stack putImmutable: (stack addImmutable: #page2))
].

add: (NavStackChrome applyToScroll: (ScrollView new … yourself) model: model);
```

Nav bar stays outside `applyToScroll:` so the title updates while the body slides (Flyout-matched 320 ms).

Insert/remove stack edits that do not push or pop a page omit `withNav:` (no slide).