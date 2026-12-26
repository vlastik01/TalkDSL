# Migration gap — AppTheme

- **Category:** `Other`
- **Source:** CommunityToolkit.Maui AppThemeColor / AppThemeObject / AppThemeResource + UserAppTheme toggle
- **Message:** switch_Toggled / UserAppTheme
- **Status:** Resolved (bundled TalkDSL catalog).

## Implemented Smalltalk

```smalltalk
"In init:"
#isDarkTheme -> false.
#status -> 'Light theme'.

"In update:model:"
#switch_Toggled -> [
    | next dark |
    dark := (msg at: #value) == true.
    next := model at: #isDarkTheme putImmutable: dark.
    next at: #status putImmutable: (dark ifTrue: [ 'Dark theme' ] ifFalse: [ 'Light theme' ])
].
```

## Host / emitter notes

- Page resources `AppThemeColor` / `AppThemeObject` migrate to `{AppThemeBinding Light=…, Dark=…}` strings.
- `{mct:AppThemeResource Key}` resolves through the style catalog into those bindings.
- Root layout gets `userAppTheme: (((model at: #isDarkTheme) == true) ifTrue: [ #dark ] ifFalse: [ #light ])`.
- `#switch_Toggled` and `#status -> 'Light theme'` emit only when the page has a theme Switch or `UserAppTheme` code-behind. AppThemeBinding-only pages keep `#isDarkTheme`.
- Live / desktop hosts resolve AppThemeBinding from `userAppTheme:` without flipping Avalonia Fluent `ThemeVariant` (canvas stays Light).
