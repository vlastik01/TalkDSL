// Auto-generated SmallSharp Kotlin Runnable Entry Point
package com.smallsharp.generated

import java.awt.BorderLayout
import java.awt.Color
import java.awt.Component
import java.awt.Cursor
import java.awt.Dimension
import java.awt.Font
import java.awt.GraphicsEnvironment
import java.awt.event.MouseAdapter
import java.awt.event.MouseEvent
import javax.swing.BorderFactory
import javax.swing.Box
import javax.swing.BoxLayout
import javax.swing.JButton
import javax.swing.JCheckBox
import javax.swing.JComboBox
import javax.swing.JComponent
import javax.swing.JFrame
import javax.swing.JLabel
import javax.swing.JPanel
import javax.swing.JScrollPane
import javax.swing.JTextField
import javax.swing.OverlayLayout
import javax.swing.SwingConstants
import javax.swing.SwingUtilities
import javax.swing.event.DocumentEvent
import javax.swing.event.DocumentListener

private val ssAvailableApps = listOf("CounterApp", "TodoApp", "MyCounterApp", "AsyncDemoApp", "AsyncTimerApp", "FlyoutMenuApp")

private fun ssCreateMvuApp(name: String): SmallSharpMVUApp? = when (name) {
    "CounterApp" -> CounterApp()
    "TodoApp" -> TodoApp()
    "MyCounterApp" -> MyCounterApp()
    "AsyncDemoApp" -> AsyncDemoApp()
    "AsyncTimerApp" -> AsyncTimerApp()
    "FlyoutMenuApp" -> FlyoutMenuApp()
    else -> null
}

private fun ssFindLastButton(node: SmallSharpWidget?): SmallSharpWidget? {
    if (node == null) return null
    var found: SmallSharpWidget? = if (node.kind == "Button") node else null
    for (child in node.children) {
        ssFindLastButton(child)?.let { found = it }
    }
    return found
}

private fun ssRunSmokeTest(appName: String) {
    ssCreateMvuApp(appName)?.let { app ->
        val store = SmallSharpMVUStore(app)
        try {
            val tree = store.render()
            println("[Kotlin:$appName] init=${store.model} root=$tree")
            ssFindLastButton(tree)?.let { btn ->
                ssCallBlock(btn.prop("onTap"))
                println("[Kotlin:$appName] after tap=${store.model}")
            }
        } finally {
            store.dispose()
        }
    }
    val checkout = CheckoutService()
    val receipt = checkout.processOrderAmountTaxRateUserId(100, 0.08, "kotlin-user")
    val androidReceipt = checkout.syncOrderAndroid("kotlin-android-user")
    println("[Kotlin:CheckoutService] total=${checkout.lastTotal} receipt=$receipt android=$androidReceipt")
}

private fun toAwtColor(color: SmallSharpColor?): Color? {
    if (color == null) return null
    val a = ((color.argb ushr 24) and 0xFF).toInt()
    val r = ((color.argb ushr 16) and 0xFF).toInt()
    val g = ((color.argb ushr 8) and 0xFF).toInt()
    val b = (color.argb and 0xFF).toInt()
    return Color(r, g, b, a)
}

private fun buildSwingWidget(node: SmallSharpWidget): JComponent {
    val comp: JComponent = when (node.kind) {
        "VerticalStack", "Card" -> JPanel().apply {
            layout = BoxLayout(this, BoxLayout.Y_AXIS)
            isOpaque = false
            val sp = node.doubleProp("spacing", 8.0).toInt()
            node.children.forEachIndexed { idx, child ->
                if (idx > 0) add(Box.createVerticalStrut(sp))
                val c = buildSwingWidget(child)
                c.alignmentX = Component.LEFT_ALIGNMENT
                add(c)
            }
        }
        "HorizontalStack", "ResponsiveStack" -> JPanel().apply {
            layout = BoxLayout(this, BoxLayout.X_AXIS)
            isOpaque = false
            val sp = node.doubleProp("spacing", 8.0).toInt()
            node.children.forEachIndexed { idx, child ->
                if (idx > 0) add(Box.createHorizontalStrut(sp))
                add(buildSwingWidget(child))
            }
        }
        "ScrollView" -> {
            val inner = JPanel().apply {
                layout = BoxLayout(this, BoxLayout.Y_AXIS)
                isOpaque = false
                node.children.forEach { add(buildSwingWidget(it)) }
            }
            JScrollPane(inner)
        }
        "Flyout" -> ssBuildFlyout(node)
        "Label" -> JLabel(node.stringProp("text", "")).apply {
            val size = node.doubleProp("fontSize", 16.0).toFloat()
            val style = (if (node.boolProp("bold")) Font.BOLD else 0) or (if (node.boolProp("italic")) Font.ITALIC else 0)
            font = font.deriveFont(style, size)
            // MAUI / iOS label primary when color is omitted.
            foreground = toAwtColor(node.colorProp("foregroundColor") ?: node.colorProp("color")) ?: Color(0x1C, 0x1C, 0x1E)
        }
        "Button" -> JButton(node.stringProp("text", "Button")).apply {
            // Mac Catalyst / default MAUI Button: system-blue text on a clear fill.
            val bg = toAwtColor(node.colorProp("backgroundColor"))
            val isTransparent = bg == null || bg.alpha < 8
            val isWhiteFill = bg != null && !isTransparent && bg.red > 240 && bg.green > 240 && bg.blue > 240
            background = bg ?: Color(0, 0, 0, 0)
            foreground = toAwtColor(node.colorProp("foregroundColor") ?: node.colorProp("color")) ?: Color(0x00, 0x7A, 0xFF)
            isOpaque = !isTransparent
            isContentAreaFilled = !isTransparent
            isBorderPainted = isWhiteFill
            if (isWhiteFill) border = BorderFactory.createLineBorder(Color(0xC6, 0xC6, 0xC8))
            horizontalAlignment = SwingConstants.LEFT
            val onTap = node.prop("onTap")
            if (onTap != null) addActionListener { ssCallBlock(onTap) }
        }
        "TextField" -> JTextField(node.stringProp("text", ""), 20).apply {
            val initialText = node.stringProp("text", "")
            val placeholder = node.stringProp("placeholder", "")
            if (placeholder.isNotEmpty()) toolTipText = placeholder
            val idleBorderColor = toAwtColor(node.colorProp("borderColor") ?: node.colorProp("stroke"))
            val focusBorderColor = toAwtColor(node.colorProp("focusBorderColor"))
            val stockBorder = border
            fun applyFieldBorder(focused: Boolean) {
                val c = if (focused) (focusBorderColor ?: idleBorderColor) else idleBorderColor
                border = when {
                    c != null && focused && focusBorderColor != null -> BorderFactory.createLineBorder(c, 3)
                    c != null -> BorderFactory.createLineBorder(c, 2)
                    else -> stockBorder
                }
            }
            if (idleBorderColor != null || focusBorderColor != null) {
                applyFieldBorder(false)
                addFocusListener(object : java.awt.event.FocusAdapter() {
                    override fun focusGained(e: java.awt.event.FocusEvent?) = applyFieldBorder(true)
                    override fun focusLost(e: java.awt.event.FocusEvent?) = applyFieldBorder(false)
                })
            }
            val onChange = node.prop("onChange")
            if (onChange != null) {
                document.addDocumentListener(object : DocumentListener {
                    private fun notifyChange() {
                        val latest = text
                        if (latest != initialText) SwingUtilities.invokeLater { ssCallBlock(onChange, latest) }
                    }
                    override fun insertUpdate(e: DocumentEvent?) = notifyChange()
                    override fun removeUpdate(e: DocumentEvent?) = notifyChange()
                    override fun changedUpdate(e: DocumentEvent?) = notifyChange()
                })
            }
            val onSubmit = node.prop("onSubmit")
            if (onSubmit != null) addActionListener { ssCallBlock(onSubmit) }
            if (node.boolProp("selectAllOnFocus")) {
                addFocusListener(object : java.awt.event.FocusAdapter() {
                    override fun focusGained(e: java.awt.event.FocusEvent?) {
                        SwingUtilities.invokeLater { selectAll() }
                    }
                })
            }
        }
        "Switch" -> JCheckBox(node.stringProp("text", ""), node.boolProp("isOn")).apply {
            isOpaque = false
            foreground = toAwtColor(node.colorProp("foregroundColor") ?: node.colorProp("color")) ?: Color(0xE6, 0xE6, 0xF0)
            val onChange = node.prop("onChange")
            if (onChange != null) addActionListener { ssCallBlock(onChange, isSelected) }
        }
        "Spacer" -> (Box.createRigidArea(Dimension(node.doubleProp("minLength", 12.0).toInt(), node.doubleProp("minLength", 12.0).toInt())) as JComponent)
        "ListView" -> JPanel().apply {
            // MAUI ListView rows with hairline separators and gray selection.
            layout = BoxLayout(this, BoxLayout.Y_AXIS)
            isOpaque = true
            background = Color.WHITE
            border = BorderFactory.createMatteBorder(1, 0, 1, 0, Color(0xC6, 0xC6, 0xC8))
            val items = node.prop("items") as? List<*> ?: emptyList<Any?>()
            val onSelect = node.prop("onSelect") ?: node.prop("onTap")
            val selected = ssAsString(node.prop("selectedItem"))
            val itemFg = toAwtColor(node.colorProp("foregroundColor") ?: node.colorProp("color")) ?: Color(0x1C, 0x1C, 0x1E)
            items.forEachIndexed { idx, item ->
                val label = ssAsString(item)
                val isSelected = selected.isNotEmpty() && label == selected
                val row = JPanel(BorderLayout()).apply {
                    isOpaque = true
                    background = if (isSelected) Color(0xD1, 0xD1, 0xD6) else Color.WHITE
                    border = BorderFactory.createCompoundBorder(
                        if (idx == items.lastIndex) BorderFactory.createEmptyBorder()
                        else BorderFactory.createMatteBorder(0, 0, 1, 0, Color(0xC6, 0xC6, 0xC8)),
                        BorderFactory.createEmptyBorder(12, 16, 12, 16))
                    minimumSize = Dimension(0, 44)
                    preferredSize = Dimension(Int.MAX_VALUE, 44)
                    maximumSize = Dimension(Int.MAX_VALUE, 44)
                    add(JLabel(label).apply {
                        foreground = itemFg
                        font = font.deriveFont(17f)
                    }, BorderLayout.CENTER)
                    if (onSelect != null) {
                        cursor = Cursor.getPredefinedCursor(Cursor.HAND_CURSOR)
                        addMouseListener(object : MouseAdapter() {
                            override fun mousePressed(e: MouseEvent?) { ssCallBlock(onSelect, item) }
                        })
                    }
                }
                add(row)
            }
        }
        else -> JLabel("[${node.kind}]").apply { foreground = Color.LIGHT_GRAY }
    }

    val pad = node.doubleProp("padding", 0.0).toInt()
    val bg = toAwtColor(node.colorProp("backgroundColor"))
    if (pad > 0 || bg != null) {
        return JPanel(BorderLayout()).apply {
            isOpaque = bg != null
            if (bg != null) background = bg
            if (pad > 0) border = BorderFactory.createEmptyBorder(pad, pad, pad, pad)
            add(comp, BorderLayout.CENTER)
        }
    }
    return comp
}

private fun ssFlyoutChild(node: SmallSharpWidget, index: Int): SmallSharpWidget? =
    node.children.getOrNull(index)?.takeIf { it.kind.isNotEmpty() }

private fun ssBuildFlyout(node: SmallSharpWidget): JComponent {
    val isOpen = node.boolProp("isOpen")
    val paneWidth = node.doubleProp("paneWidth", 250.0).toInt().coerceAtLeast(0)
    val pane = ssFlyoutChild(node, 0)
    val detail = ssFlyoutChild(node, 1)
    val onDismiss = node.prop("onDismiss")
    val root = JPanel(BorderLayout())
    root.isOpaque = false
    val content = JPanel(BorderLayout()).apply { isOpaque = false }
    if (detail != null) content.add(buildSwingWidget(detail), BorderLayout.CENTER)
    // Overlay light-dismiss: a scrim above detail (not a mouse listener on detail itself),
    // so buttons/fields keep working when the pane is closed and only scrim clicks dismiss.
    val center: JComponent = if (isOpen && onDismiss != null) {
        val stack = JPanel().apply {
            layout = OverlayLayout(this)
            isOpaque = false
        }
        // Fill the overlay stack so an empty scrim still covers the detail region.
        fun fillOverlay(child: JComponent) {
            child.alignmentX = 0f
            child.alignmentY = 0f
            child.maximumSize = Dimension(Int.MAX_VALUE, Int.MAX_VALUE)
        }
        fillOverlay(content)
        stack.add(content)
        val scrim = JPanel().apply {
            isOpaque = true
            background = Color(0, 0, 0, 96)
            addMouseListener(object : MouseAdapter() {
                override fun mousePressed(e: MouseEvent?) { ssCallBlock(onDismiss) }
            })
        }
        fillOverlay(scrim)
        stack.add(scrim)
        stack
    } else content
    root.add(center, BorderLayout.CENTER)
    if (isOpen && pane != null) {
        val drawer = JPanel(BorderLayout())
        drawer.preferredSize = Dimension(paneWidth, 0)
        // MAUI FlyoutPage chrome (light grouped background).
        drawer.background = Color(0xF2, 0xF2, 0xF7)
        drawer.add(buildSwingWidget(pane), BorderLayout.CENTER)
        root.add(drawer, BorderLayout.WEST)
    }
    return root
}

/**
 * Jetpack Compose mapping for Flyout. Children[0] is the drawer sheet and
 * Children[1] is the detail content. isOpen drives the drawer state and
 * paneWidth sizes ModalDrawerSheet. Dismissing the drawer runs onDismiss.
 */
@Suppress("unused")
private const val SmallSharpFlyoutCompose = """
@Composable
fun SmallSharpFlyout(
    node: SmallSharpWidget,
    renderChild: @Composable (SmallSharpWidget) -> Unit
) {
    val isOpen = node.boolProp("isOpen")
    val paneWidth = node.doubleProp("paneWidth", 250.0).dp
    val pane = node.children.getOrNull(0)
    val detail = node.children.getOrNull(1)
    val onDismiss = node.prop("onDismiss")
    val drawerState = rememberDrawerState(
        initialValue = if (isOpen) DrawerValue.Open else DrawerValue.Closed
    )
    var wasOpen by remember { mutableStateOf(false) }
    LaunchedEffect(isOpen) {
        if (isOpen && drawerState.currentValue != DrawerValue.Open) drawerState.open()
        else if (!isOpen && drawerState.currentValue != DrawerValue.Closed) drawerState.close()
    }
    LaunchedEffect(drawerState.currentValue, isOpen) {
        if (isOpen && drawerState.currentValue == DrawerValue.Open) {
            wasOpen = true
        } else if (wasOpen && isOpen && drawerState.currentValue == DrawerValue.Closed) {
            wasOpen = false
            if (onDismiss != null) ssCallBlock(onDismiss)
        }
    }
    ModalNavigationDrawer(
        drawerState = drawerState,
        drawerContent = {
            ModalDrawerSheet(modifier = Modifier.width(paneWidth)) {
                if (pane != null && pane.kind.isNotEmpty()) renderChild(pane)
            }
        }
    ) {
        if (detail != null && detail.kind.isNotEmpty()) renderChild(detail)
    }
}
"""

fun main(args: Array<String>) {
    val selectedApp = args.firstOrNull { !it.startsWith("--") } ?: "CounterApp"
    val smokeTest = args.contains("--smoke-test") || args.contains("--headless")
    val inspectorHost = args.firstOrNull { it.startsWith("--inspector-host=") }?.substringAfter("=")
    if (!smokeTest) {
        // Emulator loopback to host is 10.0.2.2; override with --inspector-host= for device/LAN.
        SmallSharpDevInspector.connect(hostIp = inspectorHost ?: "10.0.2.2")
    }
    if (smokeTest || GraphicsEnvironment.isHeadless() || ssCreateMvuApp(selectedApp) == null) {
        ssRunSmokeTest(selectedApp)
        return
    }

    SwingUtilities.invokeLater {
        val frame = JFrame("CounterMobileApp — Native Kotlin ($selectedApp)")
        frame.defaultCloseOperation = JFrame.EXIT_ON_CLOSE
        frame.size = Dimension(720, 520)
        // Light content canvas so migrated MAUI pages match ContentPage chrome.
        val root = JPanel(BorderLayout()).apply { background = Color.WHITE }
        val host = JPanel(BorderLayout()).apply {
            background = Color.WHITE
            border = BorderFactory.createEmptyBorder(0, 0, 0, 0)
        }
        val stateBar = JLabel("State: ...").apply {
            foreground = Color(0x3A, 0x3A, 0x3C)
            border = BorderFactory.createEmptyBorder(8, 14, 8, 14)
        }

        var currentStore: SmallSharpMVUStore? = null
        fun mount(appName: String) {
            currentStore?.dispose()
            val app = ssCreateMvuApp(appName) ?: return
            val store = SmallSharpMVUStore(app)
            currentStore = store
            frame.title = "CounterMobileApp — Native Kotlin ($appName)"
            fun repaintTree(model: Any?, tree: SmallSharpWidget?) {
                host.removeAll()
                if (tree != null) host.add(buildSwingWidget(tree), BorderLayout.NORTH)
                stateBar.text = "State: $model"
                host.revalidate()
                host.repaint()
            }
            store.subscribe { m, t -> SwingUtilities.invokeLater { repaintTree(m, t) } }
            repaintTree(store.model, store.render())
        }
        frame.addWindowListener(object : java.awt.event.WindowAdapter() {
            override fun windowClosing(e: java.awt.event.WindowEvent?) { currentStore?.dispose() }
        })

        val picker = JComboBox(ssAvailableApps.toTypedArray()).apply {
            selectedItem = selectedApp
            addActionListener { (selectedItem as? String)?.let(::mount) }
        }
        val header = JPanel(BorderLayout()).apply {
            background = Color(0xF2, 0xF2, 0xF7)
            border = BorderFactory.createCompoundBorder(
                BorderFactory.createMatteBorder(0, 0, 1, 0, Color(0xC6, 0xC6, 0xC8)),
                BorderFactory.createEmptyBorder(10, 14, 10, 14))
            add(JLabel("CounterMobileApp — Native Kotlin").apply { foreground = Color(0x1C, 0x1C, 0x1E) }, BorderLayout.WEST)
            add(picker, BorderLayout.EAST)
        }
        val footer = JPanel(BorderLayout()).apply {
            background = Color(0xF2, 0xF2, 0xF7)
            border = BorderFactory.createMatteBorder(1, 0, 0, 0, Color(0xC6, 0xC6, 0xC8))
            add(stateBar, BorderLayout.WEST)
        }
        root.add(header, BorderLayout.NORTH)
        root.add(host, BorderLayout.CENTER)
        root.add(footer, BorderLayout.SOUTH)
        frame.contentPane = root
        mount(selectedApp)
        frame.setLocationRelativeTo(null)
        frame.isVisible = true
    }
}
