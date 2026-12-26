namespace St2Native.Core.Emitters;

internal static class NativeComposeUi
{
    public static string EmitAppUi(string packageName) => $$"""
package {{packageName}}

import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.runtime.Composable
import androidx.compose.runtime.compositionLocalOf
import androidx.compose.runtime.remember
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.layout.Placeable
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import kotlin.math.max
import kotlin.math.roundToInt

val LocalDarkTheme = compositionLocalOf { false }

fun stSize(value: Any?): Int = when (value) {
    null -> 0
    is CharSequence -> value.length
    is Collection<*> -> value.size
    is Array<*> -> value.size
    else -> value.toString().length
}

fun stTodayDateString(): String = java.time.LocalDate.now().toString()

fun stHeadingDateString(): String =
    java.time.LocalDate.now().format(java.time.format.DateTimeFormatter.ofPattern("EEEE, MMM d", java.util.Locale.US))

fun stNowLongDate(): String =
    java.time.LocalDate.now().format(java.time.format.DateTimeFormatter.ofLocalizedDate(java.time.format.FormatStyle.FULL).withLocale(java.util.Locale.US))

fun stNowDateTimeTicks(): Long {
    val instant = java.time.Instant.now()
    return instant.epochSecond * 10_000_000L + instant.nano / 100L + 621_355_968_000_000_000L
}

fun stNowSortable(): String = java.time.OffsetDateTime.now().toString()

fun stScreenWidth(): Int = 800

fun stScreenHeight(): Int = 1200

fun stDouble(value: Any?): Double = value?.toString()?.toDoubleOrNull() ?: 0.0

fun stAsFixed(value: Any?, digits: Int): String =
    String.format(java.util.Locale.US, "%.${digits}f", stDouble(value))

fun stAsHex2(value: Any?): String {
    val n = kotlin.math.round(stDouble(value)).toInt().coerceIn(0, 255)
    return n.toString(16).uppercase().padStart(2, '0')
}

fun stAsTimeSpanC(value: Any?): String {
    val raw = value?.toString()?.trim().orEmpty()
    val clock = runCatching {
        java.time.LocalTime.parse(raw, java.time.format.DateTimeFormatter.ofPattern("h:mm:ss a", java.util.Locale.US))
    }.getOrNull()
    val seconds = clock?.toSecondOfDay() ?: runCatching { java.time.Duration.parse(raw).seconds.toInt() }.getOrDefault(0)
    val sign = if (seconds < 0) "-" else ""
    val abs = kotlin.math.abs(seconds)
    return sign + String.format(java.util.Locale.US, "%02d:%02d:%02d", abs / 3600, (abs % 3600) / 60, abs % 60)
}

data class ColorMetrics(val hex: String = "#808080")

fun stColorConverterMetrics(value: Any?): ColorMetrics {
    val raw = value?.toString()?.trim().orEmpty()
    val hex = if (raw.startsWith("#")) raw else "#808080"
    return ColorMetrics(hex)
}

fun stSearchMauiProperties(value: Any?): String {
    val q = value?.toString()?.trim().orEmpty()
    if (q.isEmpty()) return "No .NET MAUI properties with the name of  were found"
    val catalog = listOf("Margin", "Padding", "Width", "Height", "BackgroundColor", "Opacity", "IsVisible", "Text", "FontSize")
    val hits = catalog.filter { it.contains(q, ignoreCase = true) }
    return if (hits.isEmpty()) "No .NET MAUI properties with the name of $q were found"
    else hits.joinToString("\n")
}

fun stIndexOf(collection: Any?, needle: Any?): Int {
    val list = when (collection) {
        is Collection<*> -> collection.toList()
        is Array<*> -> collection.toList()
        else -> emptyList()
    }
    val want = needle?.toString().orEmpty()
    for (i in list.indices) {
        val item = list[i]
        if (item == needle || item?.toString() == want) return i + 1
    }
    return 0
}

fun stHexFromRgb(red: Any?, green: Any?, blue: Any?): String {
    fun byte(channel: Double) = kotlin.math.round(channel.coerceIn(0.0, 1.0) * 255.0).toInt()
    return "#" + byte(stDouble(red)).toString(16).uppercase().padStart(2, '0') +
        byte(stDouble(green)).toString(16).uppercase().padStart(2, '0') +
        byte(stDouble(blue)).toString(16).uppercase().padStart(2, '0')
}

fun stHslToRgb(hIn: Double, s: Double, l: Double): Triple<Double, Double, Double> {
    var h = hIn - kotlin.math.floor(hIn)
    if (s <= 0.0) return Triple(l, l, l)
    fun hue(p: Double, q: Double, tIn: Double): Double {
        var t = tIn
        if (t < 0) t += 1.0
        if (t > 1) t -= 1.0
        if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t
        if (t < 1.0 / 2.0) return q
        if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0
        return p
    }
    val q = if (l < 0.5) l * (1 + s) else l + s - l * s
    val p = 2 * l - q
    return Triple(hue(p, q, h + 1.0 / 3.0), hue(p, q, h), hue(p, q, h - 1.0 / 3.0))
}

fun stHexFromHsl(hue: Any?, saturation: Any?, luminosity: Any?): String {
    val rgb = stHslToRgb(stDouble(hue), stDouble(saturation), stDouble(luminosity))
    return stHexFromRgb(rgb.first, rgb.second, rgb.third)
}

fun stParseHexRgb(raw: Any?): Triple<Double, Double, Double> {
    val key = raw?.toString()?.trim()?.trim('\'', '"').orEmpty()
    val hex = if (key.startsWith("#")) key.substring(1) else key
    if (hex.length >= 6) {
        val ri = hex.substring(0, 2).toIntOrNull(16)
        val gi = hex.substring(2, 4).toIntOrNull(16)
        val bi = hex.substring(4, 6).toIntOrNull(16)
        if (ri != null && gi != null && bi != null)
            return Triple(ri / 255.0, gi / 255.0, bi / 255.0)
    }
    return Triple(0.0, 0.0, 0.0)
}

fun stRgbToHsl(r: Double, g: Double, b: Double): Triple<Double, Double, Double> {
    val max = maxOf(r, g, b)
    val min = minOf(r, g, b)
    val l = (max + min) / 2.0
    if (kotlin.math.abs(max - min) < 1e-12) return Triple(0.0, 0.0, l)
    val delta = max - min
    val s = if (l > 0.5) delta / (2.0 - max - min) else delta / (max + min)
    var h = when {
        kotlin.math.abs(r - max) < 1e-12 -> (g - b) / delta + if (g < b) 6.0 else 0.0
        kotlin.math.abs(g - max) < 1e-12 -> (b - r) / delta + 2.0
        else -> (r - g) / delta + 4.0
    }
    h /= 6.0
    return Triple(h, s, l)
}

fun stHslHue(hex: Any?): Double = stParseHexRgb(hex).let { stRgbToHsl(it.first, it.second, it.third).first }
fun stHslSaturation(hex: Any?): Double = stParseHexRgb(hex).let { stRgbToHsl(it.first, it.second, it.third).second }
fun stHslLuminosity(hex: Any?): Double = stParseHexRgb(hex).let { stRgbToHsl(it.first, it.second, it.third).third }
fun stRgbRed(hex: Any?): Double = stParseHexRgb(hex).first
fun stRgbGreen(hex: Any?): Double = stParseHexRgb(hex).second
fun stRgbBlue(hex: Any?): Double = stParseHexRgb(hex).third
fun stNearestColorName(hex: Any?): String = hex?.toString().orEmpty()

private val themeBinding = Regex("Light=([^,}]+),\\s*Dark=([^}]+)")
private val fontIdCache = mutableMapOf<String, Int>()
private val fontFamilyCache = mutableMapOf<String, FontFamily>()
private val drawableIdCache = mutableMapOf<String, Int>()

private fun parseColorValue(raw: String, dark: Boolean): Color {
    var text = raw.trim()
    val binding = themeBinding.find(text)
    if (binding != null) {
        text = if (dark) binding.groupValues[2].trim() else binding.groupValues[1].trim()
    }
    if (text.equals("white", true) || text == "#white") return Color.White
    if (text.equals("black", true) || text == "#black") return Color.Black
    if (!text.startsWith("#")) return Color(0xFF17151F)
    val hex = text.removePrefix("#")
    val value = when (hex.length) {
        6 -> ("FF$hex").toLong(16)
        8 -> hex.toLong(16)
        else -> 0xFF17151F
    }
    return Color(value)
}

@Composable
fun parseColor(raw: String): Color {
    val dark = LocalDarkTheme.current
    return remember(raw, dark) { parseColorValue(raw, dark) }
}

@Composable
fun appFont(name: String): FontFamily {
    if (name.isBlank()) return FontFamily.Default
    val context = LocalContext.current
    val key = name.lowercase().filter { it.isLetterOrDigit() }
    return fontFamilyCache.getOrPut(key) {
        val id = fontIdCache.getOrPut(key) {
            context.resources.getIdentifier(key, "font", context.packageName)
        }
        if (id == 0) FontFamily.Default else FontFamily(Font(id))
    }
}

fun listItemTitle(item: Any?): String = item?.toString().orEmpty()

@Composable
fun TalkImage(source: String, modifier: Modifier = Modifier) {
    val context = LocalContext.current
    val leaf = source.substringAfterLast('/').substringBeforeLast('.')
        .lowercase()
        .map { if (it.isLetterOrDigit() || it == '_') it else '_' }
        .joinToString("")
    val id = drawableIdCache.getOrPut(leaf) {
        context.resources.getIdentifier(leaf, "drawable", context.packageName)
    }
    if (id == 0) {
        Box(modifier)
        return
    }
    val painter = painterResource(id)
    val intrinsic = painter.intrinsicSize
    val sized = if (intrinsic.width.isFinite() && intrinsic.height.isFinite() && intrinsic.height > 0f)
        modifier.aspectRatio(intrinsic.width / intrinsic.height)
    else modifier
    Image(
        painter = painter,
        contentDescription = source,
        modifier = sized,
        contentScale = ContentScale.Fit
    )
}

data class TalkGridCell(
    val row: Int,
    val column: Int,
    val rowSpan: Int,
    val columnSpan: Int,
    val hAlign: String,
    val vAlign: String,
    val content: @Composable () -> Unit
)

class TalkGridScope {
    val cells = mutableListOf<TalkGridCell>()
    fun cell(
        row: Int,
        column: Int,
        rowSpan: Int = 1,
        columnSpan: Int = 1,
        hAlign: String = "start",
        vAlign: String = "start",
        content: @Composable () -> Unit
    ) {
        cells.add(TalkGridCell(row, column, rowSpan, columnSpan, hAlign, vAlign, content))
    }
}

@Composable
fun TalkGrid(
    columns: Int,
    rows: Int,
    columnWidths: String,
    rowHeights: String,
    spacing: Dp,
    modifier: Modifier = Modifier,
    content: TalkGridScope.() -> Unit
) {
    val scope = TalkGridScope().apply(content)
    val colCount = max(columns, 1)
    val tracks = remember(columnWidths, colCount) { parseTracks(columnWidths, colCount) }
    Layout(
        modifier = modifier,
        content = { scope.cells.forEach { it.content() } }
    ) { measurables, constraints ->
        val spacingPx = spacing.roundToPx()
        val maxWidth = if (constraints.hasBoundedWidth) constraints.maxWidth else Constraints.Infinity
        val colWidths = IntArray(colCount)
        val star = tracks.mapIndexed { i, t -> i to t }.filter { it.second.star > 0f }
        val placeables = arrayOfNulls<Placeable>(measurables.size)

        fun cellWidth(cell: TalkGridCell): Int {
            var width = 0
            for (c in cell.column until (cell.column + cell.columnSpan).coerceAtMost(colCount)) {
                width += colWidths[c]
                if (c > cell.column) width += spacingPx
            }
            return width
        }

        // Measure auto/fixed columns first so wrap-content tracks get a real width.
        measurables.forEachIndexed { index, measurable ->
            val cell = scope.cells[index]
            val track = tracks.getOrNull(cell.column)
            if (track == null || track.star > 0f) return@forEachIndexed
            val bound = if (track.auto) {
                if (maxWidth == Constraints.Infinity) Constraints.Infinity else maxWidth
            } else track.px
            val placeable = measurable.measure(Constraints(maxWidth = bound.coerceAtLeast(0)))
            placeables[index] = placeable
            colWidths[cell.column] = max(colWidths[cell.column], if (track.auto) placeable.width else max(track.px, placeable.width))
        }

        var used = spacingPx * max(colCount - 1, 0) + colWidths.sum()
        val remain = if (maxWidth == Constraints.Infinity) 0 else max(maxWidth - used, 0)
        val starSum = star.sumOf { it.second.star.toDouble() }.toFloat().coerceAtLeast(1f)
        for ((i, track) in star) colWidths[i] = ((remain * track.star) / starSum).roundToInt()

        measurables.forEachIndexed { index, measurable ->
            val cell = scope.cells[index]
            if (placeables[index] != null && tracks.getOrNull(cell.column)?.auto == true) return@forEachIndexed
            val width = cellWidth(cell)
            val childConstraints = if (width > 0) Constraints(maxWidth = width) else Constraints()
            placeables[index] = measurable.measure(childConstraints)
        }

        val rowCount = max(rows, (scope.cells.maxOfOrNull { it.row + it.rowSpan } ?: 1))
        val rowHeightsPx = IntArray(max(rowCount, 1))
        placeables.forEachIndexed { index, placeable ->
            val cell = scope.cells[index]
            val p = placeable ?: return@forEachIndexed
            if (cell.rowSpan <= 1) {
                rowHeightsPx[cell.row] = max(rowHeightsPx[cell.row], p.height)
            }
        }
        placeables.forEachIndexed { index, placeable ->
            val cell = scope.cells[index]
            val p = placeable ?: return@forEachIndexed
            if (cell.rowSpan <= 1) return@forEachIndexed
            var span = spacingPx * max(cell.rowSpan - 1, 0)
            for (r in cell.row until (cell.row + cell.rowSpan).coerceAtMost(rowHeightsPx.size)) span += rowHeightsPx[r]
            if (p.height > span) {
                val last = (cell.row + cell.rowSpan - 1).coerceAtMost(rowHeightsPx.lastIndex)
                rowHeightsPx[last] += p.height - span
            }
        }
        val height = rowHeightsPx.sum() + spacingPx * max(rowHeightsPx.size - 1, 0)
        val contentWidth = colWidths.sum() + spacingPx * max(colCount - 1, 0)
        val width = if (constraints.hasBoundedWidth) constraints.maxWidth else contentWidth
        layout(width.coerceAtLeast(constraints.minWidth), height.coerceAtLeast(constraints.minHeight)) {
            placeables.forEachIndexed { index, placeable ->
                val cell = scope.cells[index]
                val p = placeable ?: return@forEachIndexed
                var x = 0
                for (c in 0 until cell.column) x += colWidths[c] + spacingPx
                var y = 0
                for (r in 0 until cell.row) y += rowHeightsPx[r] + spacingPx
                var cellW = 0
                for (c in cell.column until (cell.column + cell.columnSpan).coerceAtMost(colCount)) {
                    cellW += colWidths[c]
                    if (c > cell.column) cellW += spacingPx
                }
                var cellH = spacingPx * max(cell.rowSpan - 1, 0)
                for (r in cell.row until (cell.row + cell.rowSpan).coerceAtMost(rowHeightsPx.size)) cellH += rowHeightsPx[r]
                val dx = when (cell.hAlign) {
                    "center" -> ((cellW - p.width) / 2).coerceAtLeast(0)
                    "end" -> (cellW - p.width).coerceAtLeast(0)
                    else -> 0
                }
                val vAlign = if (cell.vAlign == "start" && cell.rowSpan > 1) "center" else cell.vAlign
                val dy = when (vAlign) {
                    "center" -> ((cellH - p.height) / 2).coerceAtLeast(0)
                    "end" -> (cellH - p.height).coerceAtLeast(0)
                    else -> 0
                }
                p.placeRelative(x + dx, y + dy)
            }
        }
    }
}

private data class Track(val auto: Boolean, val star: Float, val px: Int)

private fun parseTracks(spec: String, count: Int): List<Track> {
    val parts = spec.split(',').map { it.trim() }.filter { it.isNotEmpty() }
    val tracks = MutableList(count) { Track(auto = false, star = 1f, px = 0) }
    for (i in 0 until count) {
        val part = parts.getOrNull(i) ?: "*"
        tracks[i] = when {
            part.equals("auto", true) -> Track(true, 0f, 0)
            part.endsWith("*") -> Track(false, part.removeSuffix("*").ifBlank { "1" }.toFloatOrNull() ?: 1f, 0)
            else -> Track(false, 0f, part.toFloatOrNull()?.roundToInt() ?: 0)
        }
    }
    return tracks
}
""";
}
