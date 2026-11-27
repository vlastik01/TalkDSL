package com.smallsharp.generated

val ssAndroidAvailableApps = listOf("CounterApp", "TodoApp", "MyCounterApp", "AsyncDemoApp", "AsyncTimerApp", "FlyoutMenuApp")

fun ssCreateMvuApp(name: String): SmallSharpMVUApp? = when (name) {
    "CounterApp" -> CounterApp()
    "TodoApp" -> TodoApp()
    "MyCounterApp" -> MyCounterApp()
    "AsyncDemoApp" -> AsyncDemoApp()
    "AsyncTimerApp" -> AsyncTimerApp()
    "FlyoutMenuApp" -> FlyoutMenuApp()
    else -> null
}
