package com.smallsharp.generated

val ssAndroidAvailableApps = listOf("MigratedFlyoutApp")

fun ssCreateMvuApp(name: String): SmallSharpMVUApp? = when (name) {
    "MigratedFlyoutApp" -> MigratedFlyoutApp()
    else -> null
}
