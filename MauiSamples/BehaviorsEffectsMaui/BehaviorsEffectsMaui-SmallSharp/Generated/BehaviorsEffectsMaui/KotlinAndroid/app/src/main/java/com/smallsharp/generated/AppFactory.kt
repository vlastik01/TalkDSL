package com.smallsharp.generated

val ssAndroidAvailableApps = listOf("BehaviorsEffectsMauiApp")

fun ssCreateMvuApp(name: String): SmallSharpMVUApp? = when (name) {
    "BehaviorsEffectsMauiApp" -> BehaviorsEffectsMauiApp()
    else -> null
}
