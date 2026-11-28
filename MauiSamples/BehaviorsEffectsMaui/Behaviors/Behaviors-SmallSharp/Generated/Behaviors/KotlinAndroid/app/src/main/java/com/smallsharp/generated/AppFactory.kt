package com.smallsharp.generated

val ssAndroidAvailableApps = listOf("BehaviorsApp")

fun ssCreateMvuApp(name: String): SmallSharpMVUApp? = when (name) {
    "BehaviorsApp" -> BehaviorsApp()
    else -> null
}
