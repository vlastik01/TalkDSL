"Platform extension for the migrated Flyout status bar. No MAUI handler."

FlyoutChrome class >> applyStatusBarForRoute: route [
    <protocol: 'native-macos'>
    ^ 'macos-status:' , (route asString)
]
