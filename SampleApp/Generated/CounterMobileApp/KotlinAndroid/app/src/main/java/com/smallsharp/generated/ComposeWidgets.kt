package com.smallsharp.generated

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TextField
import androidx.compose.material3.TextFieldDefaults
import androidx.compose.material3.DrawerValue
import androidx.compose.material3.ModalDrawerSheet
import androidx.compose.material3.ModalNavigationDrawer
import androidx.compose.material3.rememberDrawerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.key.Key
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.key
import androidx.compose.ui.input.key.onKeyEvent
import androidx.compose.ui.input.key.onPreviewKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.delay

@Composable
fun RenderWidget(node: SmallSharpWidget, onChanged: () -> Unit) {
    when (node.kind) {
        "ScrollView" -> {
            Column(
                modifier = Modifier
                    .fillMaxSize()
                    .verticalScroll(rememberScrollState())
            ) {
                node.children.forEach { child -> RenderWidget(child, onChanged) }
            }
        }
        "VerticalStack", "Card", "Border" -> {
            val spacing = node.doubleProp("spacing", 8.0).dp
            val pad = node.doubleProp("padding", 0.0).dp
            val bg = parseComposeColor(node.colorProp("backgroundColor")) ?: Color.Transparent
            val border = parseComposeColor(node.colorProp("borderColor") ?: node.colorProp("stroke"))
            val defaultRadius = if (node.kind == "Card" || node.kind == "Border") 10.0 else 0.0
            val radius = node.doubleProp("cornerRadius", defaultRadius).dp
            val opacity = node.doubleProp("opacity", 1.0).toFloat().coerceIn(0f, 1f)
            val shape = RoundedCornerShape(radius)
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .then(node.boxSize())
                    .alpha(opacity)
                    .then(
                        if (border != null) Modifier.border(
                            width = node.doubleProp("strokeThickness", 1.0).dp,
                            color = border,
                            shape = shape
                        ) else Modifier
                    )
                    .background(bg, shape)
                    .padding(pad),
                verticalArrangement = Arrangement.spacedBy(spacing)
            ) {
                node.children.forEach { child -> RenderWidget(child, onChanged) }
            }
        }
        "HorizontalStack" -> {
            val spacing = node.doubleProp("spacing", 8.0).dp
            val pad = node.doubleProp("padding", 0.0).dp
            val bg = parseComposeColor(node.colorProp("backgroundColor")) ?: Color.Transparent
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .background(bg)
                    .padding(pad),
                horizontalArrangement = Arrangement.spacedBy(spacing),
                verticalAlignment = Alignment.CenterVertically
            ) {
                node.children.forEach { child -> RenderWidget(child, onChanged) }
            }
        }
        "Label" -> {
            val text = node.stringProp("text", "")
            val size = node.doubleProp("fontSize", 16.0).sp
            val color = parseComposeColor(node.colorProp("foregroundColor") ?: node.colorProp("color"))
                ?: Color(0xFF1C1C1E)
            val bold = node.boolProp("bold")
            val italic = node.boolProp("italic")
            val pad = node.doubleProp("padding", 0.0).dp
            Text(
                text = text,
                fontSize = size,
                color = color,
                fontWeight = if (bold) FontWeight.Bold else FontWeight.Normal,
                fontStyle = if (italic) FontStyle.Italic else FontStyle.Normal,
                modifier = Modifier.padding(pad)
            )
        }
        "Button" -> {
            val text = node.stringProp("text", "Button")
            val bg = parseComposeColor(node.colorProp("backgroundColor"))
            val fg = parseComposeColor(node.colorProp("foregroundColor") ?: node.colorProp("color"))
                ?: Color(0xFF007AFF)
            val transparent = bg == null || bg.alpha < 0.05f
            val onTap = node.prop("onTap")
            val shape = RoundedCornerShape(node.doubleProp("cornerRadius", if (transparent) 0.0 else 8.0).dp)
            val pad = node.doubleProp("padding", 8.0).dp
            val stretch = node.stringProp("alignment").contains("stretch")
            val edge = node.dockEdge()
            // Dock slots and stretch alignment fill the space the panel measured.
            // Material's default 24dp content padding wraps "Left" inside an 80dp chip.
            val buttonMod = when (edge) {
                "left", "right" -> Modifier.fillMaxHeight().then(node.boxSize())
                "top", "bottom" -> Modifier.fillMaxWidth().then(node.boxSize())
                else -> (if (stretch) Modifier.fillMaxSize() else Modifier).then(node.boxSize())
            }
            val label = @Composable {
                Text(
                    text = text,
                    color = fg,
                    maxLines = 1,
                    softWrap = false,
                    overflow = TextOverflow.Ellipsis,
                    textAlign = TextAlign.Center,
                    modifier = Modifier.fillMaxWidth()
                )
            }
            if (transparent) {
                TextButton(
                    onClick = {
                        if (onTap != null) ssCallBlock(onTap)
                        onChanged()
                    },
                    modifier = buttonMod,
                    contentPadding = PaddingValues(pad)
                ) { label() }
            } else {
                Button(
                    onClick = {
                        if (onTap != null) ssCallBlock(onTap)
                        onChanged()
                    },
                    modifier = buttonMod,
                    contentPadding = PaddingValues(pad),
                    colors = ButtonDefaults.buttonColors(
                        containerColor = bg ?: Color(0xFF512BD4),
                        contentColor = fg
                    ),
                    shape = shape
                ) { label() }
            }
        }
        "TextField" -> {
            val modelText = node.stringProp("text", "")
            val onChange = node.prop("onChange")
            val onSubmit = node.prop("onSubmit")
            val selectAll = node.boolProp("selectAllOnFocus")
            val idleBorder = parseComposeColor(node.colorProp("borderColor") ?: node.colorProp("stroke"))
            val focusBorder = parseComposeColor(node.colorProp("focusBorderColor"))
            val focusManager = LocalFocusManager.current
            val keyboard = LocalSoftwareKeyboardController.current
            var tfv by remember {
                mutableStateOf(TextFieldValue(modelText, TextRange(modelText.length)))
            }
            var focused by remember { mutableStateOf(false) }
            val activeBorder = if (focused) (focusBorder ?: idleBorder) else idleBorder
            val hideIndicator = activeBorder != null
            // Keep Compose text in sync when MVU model text changes (without clobbering selection).
            LaunchedEffect(modelText) {
                if (modelText != tfv.text) {
                    tfv = TextFieldValue(modelText, TextRange(modelText.length))
                }
            }
            // Select-all must run after focus settles; onFocusChanged alone is flaky on Android.
            LaunchedEffect(focused, selectAll, modelText) {
                if (focused && selectAll && tfv.text.isNotEmpty()) {
                    delay(16)
                    tfv = tfv.copy(selection = TextRange(0, tfv.text.length))
                }
            }
            fun fireSubmit() {
                if (onSubmit == null) return
                ssCallBlock(onSubmit)
                keyboard?.hide()
                focusManager.clearFocus()
                onChanged()
            }
            fun isSubmitKey(e: androidx.compose.ui.input.key.KeyEvent): Boolean =
                (e.key == Key.Enter || e.key == Key.NumPadEnter) &&
                    (e.type == KeyEventType.KeyUp || e.type == KeyEventType.KeyDown)
            TextField(
                value = tfv,
                onValueChange = { incoming ->
                    // Soft keyboards / adb sometimes insert '\n' instead of IME Done.
                    if (incoming.text.contains('\n') || incoming.text.contains('\r')) {
                        val cleaned = incoming.text.replace("\r", "").replace("\n", "")
                        tfv = incoming.copy(text = cleaned, selection = TextRange(cleaned.length))
                        if (onChange != null) ssCallBlock(onChange, cleaned)
                        onChanged()
                        fireSubmit()
                        return@TextField
                    }
                    tfv = incoming
                    if (onChange != null) ssCallBlock(onChange, incoming.text)
                    onChanged()
                },
                placeholder = {
                    val ph = node.stringProp("placeholder", "")
                    if (ph.isNotEmpty()) Text(ph)
                },
                singleLine = true,
                keyboardOptions = KeyboardOptions(
                    imeAction = ImeAction.Done,
                    keyboardType = KeyboardType.Text
                ),
                keyboardActions = KeyboardActions(
                    onDone = { fireSubmit() },
                    onGo = { fireSubmit() },
                    onSend = { fireSubmit() },
                    onSearch = { fireSubmit() }
                ),
                // borderColor: idle; focusBorderColor: focused. Hide Material indicator under custom stroke.
                colors = if (hideIndicator) {
                    TextFieldDefaults.colors(
                        focusedIndicatorColor = Color.Transparent,
                        unfocusedIndicatorColor = Color.Transparent,
                        disabledIndicatorColor = Color.Transparent
                    )
                } else {
                    TextFieldDefaults.colors()
                },
                modifier = Modifier
                    .fillMaxWidth()
                    .onFocusChanged { st -> focused = st.isFocused }
                    .onPreviewKeyEvent { e ->
                        if (isSubmitKey(e)) {
                            if (e.type == KeyEventType.KeyUp) fireSubmit()
                            true
                        } else false
                    }
                    .onKeyEvent { e ->
                        if (isSubmitKey(e)) {
                            if (e.type == KeyEventType.KeyUp) fireSubmit()
                            true
                        } else false
                    }
                    .then(
                        if (activeBorder != null)
                            Modifier.border(
                                if (focused && focusBorder != null) 3.dp else 2.dp,
                                activeBorder,
                                RoundedCornerShape(8.dp)
                            )
                        else Modifier
                    )
            )
        }
        "Switch" -> {
            var on by remember(node) { mutableStateOf(node.boolProp("isOn")) }
            val label = node.stringProp("text", "")
            val onChange = node.prop("onChange")
            Row(verticalAlignment = Alignment.CenterVertically) {
                if (label.isNotEmpty()) {
                    Text(label, modifier = Modifier.padding(end = 8.dp))
                }
                Switch(checked = on, onCheckedChange = {
                    on = it
                    if (onChange != null) ssCallBlock(onChange, it)
                    onChanged()
                })
            }
        }
        "Spacer" -> {
            val min = node.doubleProp("minLength", 12.0).dp
            Spacer(modifier = Modifier.width(min).height(min))
        }
        "ListView" -> {
            val items = (node.prop("items") as? List<*>) ?: emptyList<Any?>()
            val selected = ssAsString(node.prop("selectedItem"))
            val onSelect = node.prop("onSelect") ?: node.prop("onTap")
            val itemFg = parseComposeColor(node.colorProp("foregroundColor") ?: node.colorProp("color"))
                ?: Color(0xFF1C1C1E)
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .border(width = 1.dp, color = Color(0xFFC6C6C8))
                    .background(Color.White)
            ) {
                items.forEachIndexed { idx, item ->
                    val label = ssAsString(item)
                    val isSelected = selected.isNotEmpty() && label == selected
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .background(if (isSelected) Color(0xFFD1D1D6) else Color.White)
                            .clickable {
                                if (onSelect != null) ssCallBlock(onSelect, item)
                                onChanged()
                            }
                            .padding(horizontal = 16.dp, vertical = 12.dp)
                            .then(
                                if (idx == items.lastIndex) Modifier
                                else Modifier.border(width = 0.dp, color = Color.Transparent)
                            )
                    ) {
                        Column {
                            Text(text = label, color = itemFg, fontSize = 17.sp)
                            if (idx != items.lastIndex) {
                                Spacer(modifier = Modifier.height(0.dp))
                            }
                        }
                    }
                    if (idx != items.lastIndex) {
                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(1.dp)
                                .background(Color(0xFFC6C6C8))
                        )
                    }
                }
            }
        }
        "DockPanel" -> SmallSharpDock(node, onChanged)
        "Flyout" -> SmallSharpFlyout(node, onChanged)
        else -> {
            // Unknown widgets still paint children so pages aren't blank (e.g. future containers).
            if (node.children.isNotEmpty()) {
                Column(modifier = Modifier.fillMaxWidth()) {
                    node.children.forEach { child -> RenderWidget(child, onChanged) }
                }
            } else {
                Text("[${node.kind}]", color = Color.Gray)
            }
        }
    }
}

@Composable
fun SmallSharpFlyout(node: SmallSharpWidget, onChanged: () -> Unit) {
    val isOpen = node.boolProp("isOpen")
    val paneWidth = node.doubleProp("paneWidth", 250.0).dp
    val pane = node.children.getOrNull(0)
    val detail = node.children.getOrNull(1)
    val onDismiss = node.prop("onDismiss")
    val drawerState = rememberDrawerState(initialValue = DrawerValue.Closed)
    // Same race as Avalonia SplitView: the Open-menu tap lands on the scrim as the drawer
    // opens and would immediately dismiss. Arm scrim/gesture dismiss only after open settles.
    var dismissArmed by remember { mutableStateOf(false) }

    LaunchedEffect(isOpen) {
        if (isOpen) {
            dismissArmed = false
            if (drawerState.targetValue != DrawerValue.Open) {
                drawerState.open()
            }
            // Let the opening pointer-up finish before scrim clicks can close.
            delay(50)
            dismissArmed = true
        } else {
            dismissArmed = false
            if (drawerState.targetValue != DrawerValue.Closed) {
                drawerState.close()
            }
        }
    }
    LaunchedEffect(drawerState.currentValue, isOpen, dismissArmed) {
        if (isOpen && dismissArmed && drawerState.currentValue == DrawerValue.Closed) {
            dismissArmed = false
            if (onDismiss != null) {
                ssCallBlock(onDismiss)
                onChanged()
            }
        }
    }

    ModalNavigationDrawer(
        drawerState = drawerState,
        // Scrim close is gated on gesturesEnabled in Material3; keep off until armed.
        gesturesEnabled = isOpen && dismissArmed,
        drawerContent = {
            ModalDrawerSheet(modifier = Modifier.width(paneWidth)) {
                Column(
                    modifier = Modifier
                        .fillMaxHeight()
                        .verticalScroll(rememberScrollState())
                        .background(Color.White)
                ) {
                    if (pane != null && pane.kind.isNotEmpty()) RenderWidget(pane, onChanged)
                }
            }
        }
    ) {
        Box(modifier = Modifier.fillMaxSize().background(Color.White)) {
            if (detail != null && detail.kind.isNotEmpty()) RenderWidget(detail, onChanged)
        }
    }
}

private fun SmallSharpWidget.boxSize(): Modifier {
    var m: Modifier = Modifier
    if (prop("width") != null) m = m.width(doubleProp("width").dp)
    if (prop("height") != null) m = m.height(doubleProp("height").dp)
    return m
}

private fun SmallSharpWidget.dockEdge(): String? {
    val raw = prop("dock") ?: return null
    val name = when (raw) {
        is SmallSharpSymbol -> raw.name
        else -> ssAsString(raw).removePrefix("#")
    }.lowercase()
    return when (name) {
        "top", "bottom", "left", "right" -> name
        else -> null
    }
}

@Composable
fun SmallSharpDock(node: SmallSharpWidget, onChanged: () -> Unit) {
    val lastFill = node.prop("lastChildFill")?.let { ssBool(it) } ?: true
    val gap = node.doubleProp("spacing", 0.0)
    val hGap = node.doubleProp("horizontalSpacing", if (gap > 0.0) gap else 15.0).dp
    val vGap = node.doubleProp("verticalSpacing", if (gap > 0.0) gap else 10.0).dp
    Layout(
        modifier = Modifier.fillMaxWidth().fillMaxHeight().then(node.boxSize()),
        content = {
            node.children.forEach { child -> RenderWidget(child, onChanged) }
        }
    ) { measurables, constraints ->
        val hGapPx = hGap.roundToPx()
        val vGapPx = vGap.roundToPx()
        val maxW = if (constraints.hasBoundedWidth) constraints.maxWidth else constraints.minWidth
        val maxH = if (constraints.hasBoundedHeight) constraints.maxHeight else constraints.minHeight
        var left = 0
        var top = 0
        var right = maxW.coerceAtLeast(0)
        var bottom = maxH.coerceAtLeast(0)
        val positions = ArrayList<Triple<androidx.compose.ui.layout.Placeable, Int, Int>>(measurables.size)
        measurables.forEachIndexed { index, measurable ->
            val child = node.children.getOrNull(index)
            val edge = child?.dockEdge()
            val remainW = (right - left).coerceAtLeast(0)
            val remainH = (bottom - top).coerceAtLeast(0)
            val isLast = index == measurables.lastIndex
            val childConstraints = when (edge) {
                "top", "bottom" -> {
                    // An explicit height wins. Otherwise wrap the content; do not
                    // hand the whole remainder to the first top or bottom chip.
                    val fixedH = child?.prop("height")?.let { it.dpSizePx(this) }
                    if (fixedH != null) {
                        Constraints(
                            minWidth = remainW,
                            maxWidth = remainW,
                            minHeight = fixedH,
                            maxHeight = fixedH
                        )
                    } else {
                        Constraints(
                            minWidth = remainW,
                            maxWidth = remainW,
                            minHeight = 0,
                            maxHeight = remainH
                        )
                    }
                }
                "left", "right" -> {
                    val fixedW = child?.prop("width")?.let { it.dpSizePx(this) }
                    val w = fixedW ?: remainW
                    Constraints(
                        minWidth = w,
                        maxWidth = w,
                        minHeight = remainH,
                        maxHeight = remainH
                    )
                }
                else -> if (isLast && lastFill) {
                    Constraints.fixed(remainW, remainH)
                } else {
                    Constraints(maxWidth = remainW, maxHeight = remainH)
                }
            }
            val placeable = measurable.measure(childConstraints)
            when (edge) {
                "top" -> {
                    positions.add(Triple(placeable, left, top))
                    top += placeable.height + vGapPx
                }
                "bottom" -> {
                    // Gap sits above the bar, matching Avalonia's bottom margin.
                    bottom -= placeable.height
                    positions.add(Triple(placeable, left, bottom.coerceAtLeast(top)))
                    bottom -= vGapPx
                }
                "left" -> {
                    positions.add(Triple(placeable, left, top))
                    left += placeable.width + hGapPx
                }
                "right" -> {
                    // Gap sits to the left of the bar, between it and the center.
                    right -= placeable.width
                    positions.add(Triple(placeable, right.coerceAtLeast(left), top))
                    right -= hGapPx
                }
                else -> {
                    positions.add(Triple(placeable, left, top))
                    if (!isLast || !lastFill) top += placeable.height + vGapPx
                }
            }
        }
        layout(maxW.coerceAtLeast(0), maxH.coerceAtLeast(0)) {
            positions.forEach { (placeable, x, y) -> placeable.placeRelative(x, y) }
        }
    }
}

private fun Any?.dpSizePx(scope: androidx.compose.ui.layout.MeasureScope): Int {
    val dp = ssDouble(this).dp
    return with(scope) { dp.roundToPx() }
}

private fun parseComposeColor(color: SmallSharpColor?): Color? {
    if (color == null) return null
    val a = ((color.argb ushr 24) and 0xFF).toInt()
    val r = ((color.argb ushr 16) and 0xFF).toInt()
    val g = ((color.argb ushr 8) and 0xFF).toInt()
    val b = (color.argb and 0xFF).toInt()
    return Color(red = r / 255f, green = g / 255f, blue = b / 255f, alpha = a / 255f)
}
