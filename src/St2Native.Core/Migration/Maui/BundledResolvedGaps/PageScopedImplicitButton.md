# Migration gap — Page scoped implicit Button style

- **Category:** `Other`
- **Source:** MAUI `ContentPage.Resources` implicit `Style TargetType="Button"`
- **Message:** A page-local Button style, such as the Decimal keypad TonalButton, restyled buttons on every other page.
- **Status:** Resolved (`MauiStyleCatalog` keeps implicit styles from page XAML on that page).

## Implemented Smalltalk

```smalltalk
"Enable buttons keep the app PrimaryButton style."
add: (Button new
    text: 'Search';
    fontSize: 16;
    backgroundColor: '{AppThemeBinding Light=#512BD4, Dark=#A893FF}';
    yourself).

"Decimal keypad keeps its own page style."
add: (Button new
    text: '7';
    fontSize: 28;
    backgroundColor: '{AppThemeBinding Light=#ECE7FF, Dark=#2D2363}';
    yourself).
```

## Host / emitter notes

- App and `Resources/` dictionaries still supply the implicit Button style.
- `UsePageResources` selects the page whose `ContentPage.Resources` implicit style overrides that app style.
- A later page must not replace the implicit style already applied to an earlier page.
