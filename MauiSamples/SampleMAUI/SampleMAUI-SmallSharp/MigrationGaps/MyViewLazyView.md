# Migration gap — MyViewLazyView

- **Category:** `Other`
- **Source:** `Maui/samples/CommunityToolkit.Maui.Sample/Pages/Views/LazyView/LazyViewPage.xaml:58`
- **Message:** MAUI control <MyViewLazyView> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label.
- **Status:** Resolved (bundled SmallSharp catalog; remigrate applies `ApplyCatalogImplementations`). Sibling gaps share subject.
- **Summary:** Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Suggested Smalltalk

```smalltalk
"TODO migration gap: MyViewLazyView"
"MAUI control <MyViewLazyView> does not have a direct built-in SmallSharp widget in MVP; emitted a placeholder Label."
^ model
```

## Host / emitter notes

Replace with a custom View subclass or compose using built-in SmallSharp widgets.

## Implemented Smalltalk

```smalltalk
"In update:model:"
#todoGap -> [
    model at: #hasLazyViewLoaded putImmutable: 'true'
].
#loadLazyView_Clicked -> [
    model at: #hasLazyViewLoaded putImmutable: 'loaded on demand'
].

"In view:dispatch:"
"Replace placeholder with Card when (model at: #hasLazyViewLoaded) asString ~= ''."
add: (Card new
    padding: 12;
    add: (Label new text: 'MyView (lazy)'; alignment: #center; yourself);
    yourself).
```

