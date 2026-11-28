# Migration gap — CustomLazyView

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/LazyView/LazyViewPage.xaml:51`
- **Message:** MAUI control <CustomLazyView> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog + `~/.smallsharp/maui-resolved-gaps/`). Catalog applies on migrate via `ApplyCatalogImplementations`; no Shared/*.st change in batch-3.
- **Summary:** Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Implemented Smalltalk

Defer child content until `#hasLazyViewLoaded`; compose placeholder `Card` + button-driven load (mirrors `Load View Now`).

```smalltalk
"In init:"
^ #{
    #hasLazyViewLoaded -> false.
    #lazyChildTitle -> 'MyView content'.
    #status -> ''
}.

"In update:model:"
#todoGap -> [ model ].
#loadLazyView_Clicked -> [
    | next |
    next := model at: #hasLazyViewLoaded putImmutable: true.
    next at: #status putImmutable: 'CustomLazyView loaded'
].

"In view:dispatch:"
"Replace placeholder Label when (model at: #hasLazyViewLoaded) == false.
 When true, add Card + Label #(lazyChildTitle) instead of [Unsupported MAUI control: CustomLazyView]."
```


## Host / emitter notes

Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Agent prompt (paste into Cursor)

SmallSharp MAUI migration gap (Other).
Source: Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/LazyView/LazyViewPage.xaml:51
MAUI type: CustomLazyView on <View>
Suggested message: #todoGap
Implement the suggested Smalltalk in Shared/*.st update:model: / view:dispatch:, and any host or Platforms/*.st notes in the MigrationGaps/*.md file. Prefer declarative widget props over custom native code when possible.

