# Migration gap — NavigationPage PushAsync / PopAsync

- **Category:** `Navigation`
- **Source:** MAUI `Navigation.PushAsync` / `PopAsync` / `PopToRootAsync`
- **Status:** Resolved
- **Message:** Hierarchical stack in `#stack`; push/pop animate like Flyout chrome (320ms CubicEaseOut slide).

## Implemented Smalltalk

Copy **`Shared/NavStackChrome.st`** + **`Shared/Anim.st`** (see `BundledResolvedGaps/NavStackChrome.md` and `Anim.md`). Keep `#stack` in the app model.

`TalkDSLPushPopNavEmitter` writes a shell when the MAUI app uses `PushAsync`/`PopAsync` (and not `InsertPageBefore`). Constructor dates use `'' nowUniversalSortableString` (MAUI `DateTime.Now.ToString("u")`). BindingContext contact fields are copied into the model before push.

```smalltalk
#navigateButtonClicked -> [
    NavStackChrome withNav: #push model: (model at: #stack putImmutable: (stack addImmutable: #second))
].

add: (NavStackChrome applyToScroll: body model: model);
```

Nav bar stays outside `applyToScroll:` so the title updates while the body slides (Flyout-matched 320 ms).

Insert/remove stack edits that do not push or pop a page omit `withNav:` (no slide).