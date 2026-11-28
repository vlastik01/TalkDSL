package com.smallsharp.generated

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        try {
            SmallSharpDevInspector.connect(hostIp = intent?.getStringExtra("inspectorHost") ?: "10.0.2.2")
        } catch (_: Throwable) {
        }
        setContent {
            MaterialTheme {
                SmallSharpRoot(entryApp = "BehaviorsEffectsMauiApp")
            }
        }
    }
}

@Composable
fun SmallSharpRoot(entryApp: String) {
    val app = remember { ssCreateMvuApp(entryApp) }
    if (app == null) {
        Text("No MVU app named '$entryApp'")
        return
    }
    val store = remember { SmallSharpMVUStore(app) }
    var model by remember { mutableStateOf(store.model) }
    var tree by remember { mutableStateOf(store.render()) }

    DisposableEffect(store) {
        onDispose { store.dispose() }
    }

    fun refresh() {
        model = store.model
        tree = store.render()
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(Color.White)
    ) {
        Box(
            modifier = Modifier
                .weight(1f)
                .fillMaxWidth()
        ) {
            val root = tree
            if (root != null) {
                RenderWidget(root) { refresh() }
            }
        }
        Text(
            text = "State: " + ssAsString(model),
            fontSize = 12.sp,
            color = Color(0xFF3A3A3C),
            modifier = Modifier
                .fillMaxWidth()
                .background(Color(0xFFF2F2F7))
                .padding(horizontal = 14.dp, vertical = 8.dp)
        )
    }
}

