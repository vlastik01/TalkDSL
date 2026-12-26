"Platform extension for the migrated Flyout status bar. No MAUI handler."

FlyoutChrome class >> applyStatusBarForRoute: route [
    <protocol: 'native-android'>
    ^ 'android-status:' , (route asString)
]
