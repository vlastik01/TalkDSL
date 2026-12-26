namespace St2Native.Core.Emitters;

/// <summary>SwiftUI runtime helpers for NativeUI iOS emit.</summary>
internal static class NativeSwiftUiUi
{
    public static string EmitAppUi() => """
import SwiftUI
import UIKit
import WebKit

var talkDarkTheme = false

func stString(_ value: Any?) -> String {
    if value == nil { return "" }
    if let s = value as? String { return s }
    return String(describing: value!)
}

func stDouble(_ value: Any?) -> Double {
    if let d = value as? Double { return d }
    if let i = value as? Int { return Double(i) }
    if let f = value as? Float { return Double(f) }
    if let n = value as? NSNumber { return n.doubleValue }
    return Double(stString(value)) ?? 0
}

func stInt(_ value: Any?) -> Int {
    if let i = value as? Int { return i }
    return Int(stDouble(value))
}

func stOptionalDouble(_ value: Any?) -> Double? {
    let raw = stString(value)
    return raw.isEmpty ? nil : Double(raw)
}

func stSize<T>(_ list: [T]) -> Int { list.count }

func stSize(_ value: Any?) -> Int {
    if value == nil { return 0 }
    if let s = value as? String { return s.count }
    if let a = value as? [Any] { return a.count }
    if let a = value as? NSArray { return a.count }
    return stString(value).count
}

func stArray<T>(_ value: [T]) -> [T] { value }

func stArray(_ value: Any?) -> [Any] {
    if let a = value as? [Any] { return a }
    if let a = value as? NSArray { return a.map { $0 } }
    return []
}

func stLast<T>(_ list: [T]) -> String {
    stString(list.last)
}

func stLast(_ value: Any?) -> String {
    stString(stArray(value).last)
}

func stAdd<T>(_ list: [T], _ item: T) -> [T] {
    list + [item]
}

func stAdd(_ list: Any?, _ item: Any?) -> [Any] {
    var items = stArray(list)
    items.append(item as Any)
    return items
}

func stDropLast<T>(_ list: [T]) -> [T] {
    Array(list.dropLast())
}

func stDropLast(_ list: Any?) -> [Any] {
    Array(stArray(list).dropLast())
}

func stIsNil(_ value: Any?) -> Bool { value == nil }

func stAt<T>(_ list: [T], _ index: Int) -> T {
    let i = max(index, 1) - 1
    if i >= 0 && i < list.count { return list[i] }
    return list[0]
}

func stAt(_ value: Any?, _ index: Int) -> Any {
    let items = stArray(value)
    let i = max(index, 1) - 1
    if i >= 0 && i < items.count { return items[i] }
    return ""
}

func stIndexOf(_ collection: Any?, _ needle: Any?) -> Int {
    let want = stString(needle)
    for (i, item) in stArray(collection).enumerated() {
        if stString(item) == want { return i + 1 }
    }
    return 0
}

func stIndexOfSubstring(_ hay: String, _ needle: String) -> Int {
    guard let r = hay.range(of: needle) else { return 0 }
    return hay.distance(from: hay.startIndex, to: r.lowerBound)
}

func stChunked(_ value: Any?, _ size: Int) -> [[Any]] {
    let items = stArray(value)
    let n = max(size, 1)
    var out: [[Any]] = []
    var i = 0
    while i < items.count {
        out.append(Array(items[i..<min(i + n, items.count)]))
        i += n
    }
    return out
}

func stCopyFromTo(_ text: String, _ from: Int, _ to: Int) -> String {
    let start = max(from, 1) - 1
    let end = max(to, from)
    if start >= text.count { return "" }
    let s = text.index(text.startIndex, offsetBy: min(start, text.count))
    let e = text.index(text.startIndex, offsetBy: min(end, text.count))
    return String(text[s..<e])
}

func stSplit(_ text: String, _ sep: String) -> [String] {
    if sep.isEmpty { return [text] }
    return text.components(separatedBy: sep).filter { !$0.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }
}

func stJsonEscape(_ text: String) -> String {
    text.replacingOccurrences(of: "\\", with: "\\\\").replacingOccurrences(of: "\"", with: "\\\"")
}

func stTodayDateString() -> String {
    let f = DateFormatter()
    f.calendar = Calendar(identifier: .gregorian)
    f.locale = Locale(identifier: "en_US_POSIX")
    f.dateFormat = "yyyy-MM-dd"
    return f.string(from: Date())
}

func stHeadingDateString() -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US")
    f.dateFormat = "EEEE, MMM d"
    return f.string(from: Date())
}

func stNowLongDate() -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US")
    f.dateStyle = .full
    return f.string(from: Date())
}

func stNowDateTimeTicks() -> Int64 {
    Int64(Date().timeIntervalSince1970 * 10_000_000) + 621_355_968_000_000_000
}

func stNowSortable() -> String {
    ISO8601DateFormatter().string(from: Date())
}

func stLocalShortTime() -> String {
    let f = DateFormatter()
    f.timeStyle = .short
    return f.string(from: Date())
}

func stNowMonthName() -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US")
    f.dateFormat = "MMMM"
    return f.string(from: Date())
}

func stNowDateTimeDisplay() -> String {
    Date().description
}

func stScreenWidth() -> Int { Int(UIScreen.main.bounds.width) }
func stScreenHeight() -> Int { Int(UIScreen.main.bounds.height) }

func stAsFixed(_ value: Any?, _ digits: Int) -> String {
    String(format: "%.\(digits)f", stDouble(value))
}

func stAsHex2(_ value: Any?) -> String {
    let n = min(max(Int(stDouble(value).rounded()), 0), 255)
    return String(format: "%02X", n)
}

func stAsGrouped0(_ value: Any?) -> String {
    let f = NumberFormatter()
    f.locale = Locale(identifier: "en_US")
    f.numberStyle = .decimal
    f.maximumFractionDigits = 0
    return f.string(from: NSNumber(value: stDouble(value))) ?? "0"
}

func stAsScientific7(_ value: Any?) -> String {
    String(format: "%.7E", stDouble(value))
}

func stAsTimeSpanC(_ value: Any?) -> String {
    let raw = stString(value)
    let parts = raw.split(separator: ":")
    if parts.count == 3, let h = Int(parts[0]), let m = Int(parts[1]), let s = Int(parts[2]) {
        return String(format: "%02d:%02d:%02d", h, m, s)
    }
    return raw
}

func stSearchMauiProperties(_ value: Any?) -> String {
    let q = stString(value).trimmingCharacters(in: .whitespacesAndNewlines)
    if q.isEmpty { return "No .NET MAUI properties with the name of  were found" }
    let catalog = ["Margin", "Padding", "Width", "Height", "BackgroundColor", "Opacity", "IsVisible", "Text", "FontSize"]
    let hits = catalog.filter { $0.localizedCaseInsensitiveContains(q) }
    return hits.isEmpty ? "No .NET MAUI properties with the name of \(q) were found" : hits.joined(separator: "\n")
}

func stHexFromRgb(_ red: Any?, _ green: Any?, _ blue: Any?) -> String {
    func byte(_ channel: Double) -> Int { Int((min(max(channel, 0), 1) * 255).rounded()) }
    return String(format: "#%02X%02X%02X", byte(stDouble(red)), byte(stDouble(green)), byte(stDouble(blue)))
}

func stHslToRgb(_ hIn: Double, _ s: Double, _ l: Double) -> (Double, Double, Double) {
    var h = hIn - floor(hIn)
    if s <= 0 { return (l, l, l) }
    func hue(_ p: Double, _ q: Double, _ tIn: Double) -> Double {
        var t = tIn
        if t < 0 { t += 1 }
        if t > 1 { t -= 1 }
        if t < 1.0 / 6.0 { return p + (q - p) * 6 * t }
        if t < 1.0 / 2.0 { return q }
        if t < 2.0 / 3.0 { return p + (q - p) * (2.0 / 3.0 - t) * 6 }
        return p
    }
    let q = l < 0.5 ? l * (1 + s) : l + s - l * s
    let p = 2 * l - q
    return (hue(p, q, h + 1.0 / 3.0), hue(p, q, h), hue(p, q, h - 1.0 / 3.0))
}

func stHexFromHsl(_ hue: Any?, _ saturation: Any?, _ luminosity: Any?) -> String {
    let rgb = stHslToRgb(stDouble(hue), stDouble(saturation), stDouble(luminosity))
    return stHexFromRgb(rgb.0, rgb.1, rgb.2)
}

func stParseHexRgb(_ raw: Any?) -> (Double, Double, Double) {
    var key = stString(raw).trimmingCharacters(in: .whitespacesAndNewlines).trimmingCharacters(in: CharacterSet(charactersIn: "'\""))
    if key.hasPrefix("#") { key.removeFirst() }
    if key.count >= 6 {
        let r = Int(key.prefix(2), radix: 16)
        let g = Int(key.dropFirst(2).prefix(2), radix: 16)
        let b = Int(key.dropFirst(4).prefix(2), radix: 16)
        if let r, let g, let b { return (Double(r) / 255, Double(g) / 255, Double(b) / 255) }
    }
    return (0, 0, 0)
}

func stRgbToHsl(_ r: Double, _ g: Double, _ b: Double) -> (Double, Double, Double) {
    let maxV = max(r, g, b)
    let minV = min(r, g, b)
    let l = (maxV + minV) / 2
    if abs(maxV - minV) < 1e-12 { return (0, 0, l) }
    let delta = maxV - minV
    let s = l > 0.5 ? delta / (2 - maxV - minV) : delta / (maxV + minV)
    var h: Double
    if abs(r - maxV) < 1e-12 { h = (g - b) / delta + (g < b ? 6 : 0) }
    else if abs(g - maxV) < 1e-12 { h = (b - r) / delta + 2 }
    else { h = (r - g) / delta + 4 }
    h /= 6
    return (h, s, l)
}

func stHslHue(_ hex: Any?) -> Double { let c = stParseHexRgb(hex); return stRgbToHsl(c.0, c.1, c.2).0 }
func stHslSaturation(_ hex: Any?) -> Double { let c = stParseHexRgb(hex); return stRgbToHsl(c.0, c.1, c.2).1 }
func stHslLuminosity(_ hex: Any?) -> Double { let c = stParseHexRgb(hex); return stRgbToHsl(c.0, c.1, c.2).2 }
func stRgbRed(_ hex: Any?) -> Double { stParseHexRgb(hex).0 }
func stRgbGreen(_ hex: Any?) -> Double { stParseHexRgb(hex).1 }
func stRgbBlue(_ hex: Any?) -> Double { stParseHexRgb(hex).2 }
func stNearestColorName(_ hex: Any?) -> String { stString(hex) }
func stColorConverterMetrics(_ value: Any?) -> String { stString(value) }

func parseColor(_ raw: String) -> Color {
    var text = raw.trimmingCharacters(in: .whitespacesAndNewlines)
    if let light = text.range(of: "Light="), let dark = text.range(of: "Dark=") {
        let lightVal = String(text[light.upperBound...]).split(separator: ",").first.map(String.init)?.trimmingCharacters(in: .whitespaces) ?? text
        var darkVal = String(text[dark.upperBound...])
        if let end = darkVal.firstIndex(of: "}") { darkVal = String(darkVal[..<end]) }
        text = talkDarkTheme ? darkVal.trimmingCharacters(in: .whitespaces) : lightVal
    }
    if text.lowercased() == "white" || text == "#white" { return .white }
    if text.lowercased() == "black" || text == "#black" { return .black }
    if !text.hasPrefix("#") { return Color(red: 23/255, green: 21/255, blue: 31/255) }
    var hex = String(text.dropFirst())
    if hex.count == 6 { hex = "FF" + hex }
    guard hex.count == 8, let value = UInt64(hex, radix: 16) else {
        return Color(red: 23/255, green: 21/255, blue: 31/255)
    }
    return Color(
        .sRGB,
        red: Double((value >> 16) & 0xFF) / 255,
        green: Double((value >> 8) & 0xFF) / 255,
        blue: Double(value & 0xFF) / 255,
        opacity: Double((value >> 24) & 0xFF) / 255
    )
}

func appFont(_ name: String, size: Double) -> Font {
    if name.isEmpty { return .system(size: size) }
    let resolved: String
    switch name {
    case "MaterialIcons", "Material Icons", "MaterialIconsRound":
        resolved = "MaterialIconsRound-Regular"
    case "InterBold":
        resolved = "Inter-Bold"
    case "InterMedium":
        resolved = "Inter-Medium"
    case "InterRegular":
        resolved = "Inter-Regular"
    case "InterSemiBold":
        resolved = "Inter-SemiBold"
    default:
        resolved = name
    }
    if UIFont(name: resolved, size: size) != nil { return .custom(resolved, size: size) }
    if UIFont(name: name, size: size) != nil { return .custom(name, size: size) }
    return .system(size: size)
}

func listItemTitle(_ item: Any?) -> String { stString(item) }

struct TalkImage: View {
    let source: String
    var body: some View {
        let leaf = source.split(separator: "/").last.map(String.init) ?? source
        let name = (leaf as NSString).deletingPathExtension
        let ext = (leaf as NSString).pathExtension
        let bundled = Bundle.main.path(forResource: name, ofType: ext.isEmpty ? "png" : ext)
            ?? Bundle.main.path(forResource: leaf, ofType: nil)
        if let ui = UIImage(named: name) ?? UIImage(named: leaf) ?? (bundled.flatMap { UIImage(contentsOfFile: $0) }) ?? UIImage(contentsOfFile: source) {
            Image(uiImage: ui).resizable().scaledToFit()
        } else {
            Color.clear.frame(width: 24, height: 24)
        }
    }
}

struct TalkTextField: View {
    @State var text: String
    var onChange: (String) -> Void
    var body: some View {
        TextField("", text: $text)
            .textFieldStyle(.roundedBorder)
            .onChange(of: text) { value in onChange(value) }
    }
}

struct TalkWebView: UIViewRepresentable {
    let source: String
    func makeUIView(context: Context) -> WKWebView { WKWebView() }
    func updateUIView(_ view: WKWebView, context: Context) {
        if let url = URL(string: source) { view.load(URLRequest(url: url)) }
    }
}

struct TalkGridMeta: Equatable {
    var row: Int
    var column: Int
    var rowSpan: Int
    var columnSpan: Int
    var hAlign: String
    var vAlign: String
}

struct TalkGridMetaKey: LayoutValueKey {
    static let defaultValue = TalkGridMeta(row: 0, column: 0, rowSpan: 1, columnSpan: 1, hAlign: "start", vAlign: "start")
}

struct TalkGridItem<Content: View>: View {
    var row: Int
    var column: Int
    var rowSpan: Int
    var columnSpan: Int
    var hAlign: String
    var vAlign: String
    @ViewBuilder var content: () -> Content
    var body: some View {
        content()
            .layoutValue(key: TalkGridMetaKey.self, value: TalkGridMeta(row: row, column: column, rowSpan: rowSpan, columnSpan: columnSpan, hAlign: hAlign, vAlign: vAlign))
    }
}

struct TalkGridTrack {
    var auto: Bool
    var star: CGFloat
    var px: CGFloat
}

func parseTracks(_ spec: String, _ count: Int) -> [TalkGridTrack] {
    let parts = spec.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
    return (0..<count).map { i in
        let part = i < parts.count ? parts[i] : "*"
        if part.lowercased() == "auto" { return TalkGridTrack(auto: true, star: 0, px: 0) }
        if part.hasSuffix("*") {
            let n = Double(part.dropLast()) ?? 1
            return TalkGridTrack(auto: false, star: CGFloat(n == 0 && part == "*" ? 1 : n), px: 0)
        }
        return TalkGridTrack(auto: false, star: 0, px: CGFloat(Double(part) ?? 0))
    }
}

struct TalkGridLayout: Layout {
    var columns: Int
    var rows: Int
    var columnWidths: String
    var rowHeights: String
    var spacing: CGFloat

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let placed = place(proposal: proposal, subviews: subviews)
        return placed.size
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let placed = place(proposal: ProposedViewSize(width: bounds.width, height: bounds.height), subviews: subviews)
        for item in placed.items {
            subviews[item.index].place(at: CGPoint(x: bounds.minX + item.x, y: bounds.minY + item.y), proposal: ProposedViewSize(width: item.w, height: item.h))
        }
    }

    private struct Item { var index: Int; var x: CGFloat; var y: CGFloat; var w: CGFloat; var h: CGFloat }
    private struct Placed { var size: CGSize; var items: [Item] }

    private func place(proposal: ProposedViewSize, subviews: Subviews) -> Placed {
        let colCount = max(columns, 1)
        let tracks = parseTracks(columnWidths, colCount)
        let maxWidth = proposal.width ?? 320
        var colW = Array(repeating: CGFloat(0), count: colCount)
        var sizes = Array(repeating: CGSize.zero, count: subviews.count)

        for (index, sub) in subviews.enumerated() {
            let meta = sub[TalkGridMetaKey.self]
            let track = tracks[min(max(meta.column, 0), colCount - 1)]
            if track.star > 0 { continue }
            let bound = track.auto ? maxWidth : track.px
            let size = sub.sizeThatFits(ProposedViewSize(width: bound, height: nil))
            sizes[index] = size
            colW[meta.column] = max(colW[meta.column], track.auto ? size.width : max(track.px, size.width))
        }
        let used = spacing * CGFloat(max(colCount - 1, 0)) + colW.reduce(0, +)
        let remain = max(maxWidth - used, 0)
        let starSum = max(tracks.filter { $0.star > 0 }.map(\.star).reduce(0, +), 1)
        for i in 0..<colCount where tracks[i].star > 0 {
            colW[i] = remain * tracks[i].star / starSum
        }
        for (index, sub) in subviews.enumerated() {
            if sizes[index] != .zero && tracks[min(max(sub[TalkGridMetaKey.self].column, 0), colCount - 1)].auto { continue }
            let meta = sub[TalkGridMetaKey.self]
            var width: CGFloat = 0
            for c in meta.column..<min(meta.column + meta.columnSpan, colCount) {
                width += colW[c]
                if c > meta.column { width += spacing }
            }
            sizes[index] = sub.sizeThatFits(ProposedViewSize(width: width > 0 ? width : nil, height: nil))
        }
        let rowCount = max(rows, (subviews.map { $0[TalkGridMetaKey.self].row + $0[TalkGridMetaKey.self].rowSpan }.max() ?? 1))
        var rowH = Array(repeating: CGFloat(0), count: max(rowCount, 1))
        for (index, sub) in subviews.enumerated() {
            let meta = sub[TalkGridMetaKey.self]
            if meta.rowSpan <= 1 && meta.row < rowH.count {
                rowH[meta.row] = max(rowH[meta.row], sizes[index].height)
            }
        }
        for (index, sub) in subviews.enumerated() {
            let meta = sub[TalkGridMetaKey.self]
            if meta.rowSpan <= 1 { continue }
            var span = spacing * CGFloat(max(meta.rowSpan - 1, 0))
            for r in meta.row..<min(meta.row + meta.rowSpan, rowH.count) { span += rowH[r] }
            if sizes[index].height > span {
                let last = min(meta.row + meta.rowSpan - 1, rowH.count - 1)
                rowH[last] += sizes[index].height - span
            }
        }
        var items: [Item] = []
        for (index, sub) in subviews.enumerated() {
            let meta = sub[TalkGridMetaKey.self]
            var x: CGFloat = 0
            for c in 0..<meta.column { x += colW[min(c, colW.count - 1)] + spacing }
            var y: CGFloat = 0
            for r in 0..<meta.row { y += rowH[min(r, rowH.count - 1)] + spacing }
            var cellW: CGFloat = 0
            for c in meta.column..<min(meta.column + meta.columnSpan, colCount) {
                cellW += colW[c]
                if c > meta.column { cellW += spacing }
            }
            var cellH = spacing * CGFloat(max(meta.rowSpan - 1, 0))
            for r in meta.row..<min(meta.row + meta.rowSpan, rowH.count) { cellH += rowH[r] }
            let dx: CGFloat = meta.hAlign == "center" ? max((cellW - sizes[index].width) / 2, 0) : meta.hAlign == "end" ? max(cellW - sizes[index].width, 0) : 0
            let vAlign = meta.vAlign == "start" && meta.rowSpan > 1 ? "center" : meta.vAlign
            let dy: CGFloat = vAlign == "center" ? max((cellH - sizes[index].height) / 2, 0) : vAlign == "end" ? max(cellH - sizes[index].height, 0) : 0
            items.append(Item(index: index, x: x + dx, y: y + dy, w: sizes[index].width, h: sizes[index].height))
        }
        let height = rowH.reduce(0, +) + spacing * CGFloat(max(rowH.count - 1, 0))
        let width = proposal.width ?? (colW.reduce(0, +) + spacing * CGFloat(max(colCount - 1, 0)))
        return Placed(size: CGSize(width: width, height: height), items: items)
    }
}

struct TalkGrid<Content: View>: View {
    var columns: Int
    var rows: Int
    var columnWidths: String
    var rowHeights: String
    var spacing: CGFloat
    @ViewBuilder var content: () -> Content
    var body: some View {
        TalkGridLayout(columns: columns, rows: rows, columnWidths: columnWidths, rowHeights: rowHeights, spacing: spacing) {
            content()
        }
    }
}
""";
}
