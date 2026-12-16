import Foundation
#if canImport(SwiftUI)
import SwiftUI
#endif
#if canImport(UIKit)
import UIKit
#endif
#if canImport(WebKit)
import WebKit
#endif
#if canImport(SwiftCryptoKitWrapper)
import SwiftCryptoKitWrapper
#endif

// MARK: - TalkDSL Swift Runtime

public struct TalkDSLSymbol: Hashable, CustomStringConvertible {
    public let name: String
    public init(_ name: String) { self.name = name }
    public var description: String { "#\(name)" }
}

/// A Smalltalk class used as a value, so `page new` can construct it.
public final class TalkDSLClassRef {
    public let name: String
    public let create: () -> Any?
    public init(_ name: String, _ create: @escaping () -> Any?) {
        self.name = name
        self.create = create
    }
}

public func ssNew(_ target: Any?) -> Any? {
    (target as? TalkDSLClassRef)?.create()
}

public func ssSend(_ target: Any?, _ name: String, _ args: Any?...) -> Any? {
    if name == "new" { return ssNew(target) }
    guard let app = target as? TalkDSLMVUApp else { return nil }
    switch name {
    case "initModel": return app.initModel()
    case "update": return app.update(args.count > 0 ? args[0] : nil, model: args.count > 1 ? args[1] : nil)
    case "view": return app.view(args.count > 0 ? args[0] : nil, dispatch: args.count > 1 ? args[1] : nil)
    case "subscriptions": return app.subscriptions(args.count > 0 ? args[0] : nil)
    default: return nil
    }
}

open class TalkDSLObject: NSObject {
    public override init() { super.init() }
    open func yourself() -> Any? { return self }
}

open class TalkDSLMVUApp: TalkDSLObject, ObservableObject {
    public override init() { super.init() }
    open func initModel() -> Any? { return ssDict([]) }
    open func update(_ msg: Any?, model: Any?) -> Any? { return model }
    open func view(_ model: Any?, dispatch: Any?) -> Any? { return TalkDSLWidget("VerticalStack") }
    open func subscriptions(_ model: Any?) -> Any? { return TalkDSLSub.none }
}

public final class TalkDSLWidget: CustomStringConvertible {
    public let kind: String
    public var props: [String: Any?] = [:]
    public var children: [TalkDSLWidget] = []

    public init(_ kind: String) { self.kind = kind }

    public var description: String {
        "a \(kind)(children: \(children.count))"
    }
}

public func ssWidgetProp(_ target: Any?, _ key: String, _ value: Any?) -> Any? {
    if let w = target as? TalkDSLWidget {
        w.props[key] = value
        return w
    }
    return target
}

public func ssWidgetFlag(_ target: Any?, _ flag: String) -> Any? {
    if let w = target as? TalkDSLWidget {
        w.props[flag] = true
        return w
    }
    return target
}

public func ssWidgetAdd(_ target: Any?, _ child: Any?) -> Any? {
    if let w = target as? TalkDSLWidget, let c = child as? TalkDSLWidget {
        w.children.append(c)
        return w
    }
    return target
}

public func ssWidgetSetChild(_ target: Any?, _ index: Int, _ child: Any?) -> Any? {
    if let w = target as? TalkDSLWidget, let c = child as? TalkDSLWidget {
        while w.children.count <= index {
            w.children.append(TalkDSLWidget(""))
        }
        w.children[index] = c
        return w
    }
    return target
}

public func ssDict(_ pairs: [(Any?, Any?)]) -> [String: Any?] {
    var result: [String: Any?] = [:]
    for (k, v) in pairs {
        result[ssKeyString(k)] = v
    }
    return result
}

public func ssKeyString(_ key: Any?) -> String {
    if let sym = key as? TalkDSLSymbol { return sym.name }
    if let str = key as? String { return str }
    return ssAsString(key)
}

public func ssAt(_ collection: Any?, _ key: Any?) -> Any? {
    if let dict = collection as? [String: Any?] {
        return dict[ssKeyString(key)] ?? nil
    }
    if let arr = collection as? [Any?] {
        let idx = ssInt(key) - 1
        if idx >= 0 && idx < arr.count { return arr[idx] }
    }
    return nil
}

public func ssAtPutImmutable(_ collection: Any?, _ key: Any?, _ value: Any?) -> Any? {
    var copy = (collection as? [String: Any?]) ?? [:]
    copy[ssKeyString(key)] = value
    return copy
}

public func ssAddImmutable(_ collection: Any?, _ item: Any?) -> Any? {
    var copy = (collection as? [Any?]) ?? []
    copy.append(item)
    return copy
}

public func ssRemoveAtImmutable(_ collection: Any?, _ index: Any?) -> Any? {
    var copy = (collection as? [Any?]) ?? []
    let idx = ssInt(index) - 1
    if idx >= 0 && idx < copy.count { copy.remove(at: idx) }
    return copy
}

public func ssSize(_ collection: Any?) -> Int {
    if let arr = collection as? [Any?] { return arr.count }
    if let dict = collection as? [String: Any?] { return dict.count }
    if let str = collection as? String { return str.count }
    return 0
}

public func ssInt(_ value: Any?) -> Int {
    if let i = value as? Int { return i }
    if let d = value as? Double { return Int(d) }
    if let s = value as? String, let i = Int(s) { return i }
    return 0
}

public func ssDouble(_ value: Any?) -> Double {
    if let d = value as? Double { return d }
    if let i = value as? Int { return Double(i) }
    if let s = value as? String, let d = Double(s) { return d }
    return 0.0
}

/// MAUI CornerRadius / RoundRectangle: uniform or "TL,TR,BL,BR".
public func ssCornerShape(_ value: Any?) -> AnyShape {
    let text = ssAsString(value).trimmingCharacters(in: .whitespacesAndNewlines)
        .trimmingCharacters(in: CharacterSet(charactersIn: "'\""))
    let parts = text.split(whereSeparator: { $0 == "," || $0 == " " })
        .compactMap { Double($0.trimmingCharacters(in: .whitespaces)) }
    if parts.count >= 4 {
        let shape = UnevenRoundedRectangle(
            topLeadingRadius: parts[0],
            bottomLeadingRadius: parts[2],
            bottomTrailingRadius: parts[3],
            topTrailingRadius: parts[1],
            style: .continuous)
        return AnyShape(shape)
    }
    let r = parts.first ?? ssDouble(value)
    return AnyShape(RoundedRectangle(cornerRadius: CGFloat(r), style: .continuous))
}

public func ssBool(_ value: Any?) -> Bool {
    if let b = value as? Bool { return b }
    return false
}

public func ssAsString(_ value: Any?) -> String {
    guard let v = value else { return "nil" }
    if let s = v as? String { return s }
    // Live `StSymbol asString` returns the bare name — not `#name` (description).
    if let sym = v as? TalkDSLSymbol { return sym.name }
    if let i = v as? Int { return String(i) }
    if let d = v as? Double {
        if d.isFinite, d.rounded() == d { return String(Int(d)) }
        return String(d)
    }
    if let b = v as? Bool { return b ? "true" : "false" }
    return String(describing: v)
}

/// BugSweeper timer label "m:ss" → next second (capped at 99:59).
public func ssBugTimerNextSecond(_ value: Any?) -> String {
    let raw = ssAsString(value)
    let parts = raw.split(separator: ":", omittingEmptySubsequences: false).map(String.init)
    var total = 0
    if parts.count == 2, let m = Int(parts[0]), let s = Int(parts[1]) {
        total = m * 60 + s
    }
    total = min(total + 1, 99 * 60 + 59)
    return "\(total / 60):\(String(format: "%02d", total % 60))"
}

public func ssAsLowercase(_ value: Any?) -> String { ssAsString(value).lowercased() }

public func ssTryParseFloat(_ value: Any?) -> Double? {
    Double(ssAsString(value).trimmingCharacters(in: .whitespacesAndNewlines))
}

/// MAUI StringFormat '{0:F1}'.
public func ssAsFixed1(_ value: Any?) -> String {
    String(format: "%.1f", ssDouble(value))
}

/// MAUI StringFormat '{0:F2}'.
public func ssAsFixed2(_ value: Any?) -> String {
    String(format: "%.2f", ssDouble(value))
}

/// MAUI StringFormat '{0:P0}' (e.g. 0.5 → "50%").
public func ssAsPercent0(_ value: Any?) -> String {
    let pct = Int((ssDouble(value) * 100.0).rounded())
    return "\(pct)%"
}

/// ControlGallery NamedColor — FlyoutPageDemo seed.
public func ssMauiNamedColors() -> [Any?] {
    func color(_ name: String, _ hex: String, _ r: Double, _ g: Double, _ b: Double, _ h: Double, _ s: Double, _ l: Double) -> Any? {
        ssDict([
            (TalkDSLSymbol("name"), name),
            (TalkDSLSymbol("hex"), hex),
            (TalkDSLSymbol("color"), hex),
            (TalkDSLSymbol("red"), r),
            (TalkDSLSymbol("green"), g),
            (TalkDSLSymbol("blue"), b),
            (TalkDSLSymbol("hue"), h),
            (TalkDSLSymbol("saturation"), s),
            (TalkDSLSymbol("luminosity"), l),
        ])
    }
    return [
        color("Aqua", "#00FFFF", 0, 1, 1, 0.5, 1, 0.5),
        color("Black", "#000000", 0, 0, 0, 0, 0, 0),
        color("Blue", "#0000FF", 0, 0, 1, 2.0 / 3.0, 1, 0.5),
        color("Fuchsia", "#FF00FF", 1, 0, 1, 5.0 / 6.0, 1, 0.5),
        color("Gray", "#808080", 0.5, 0.5, 0.5, 0, 0, 0.5),
        color("Green", "#008000", 0, 0.5, 0, 1.0 / 3.0, 1, 0.25),
        color("Lime", "#00FF00", 0, 1, 0, 1.0 / 3.0, 1, 0.5),
        color("Maroon", "#800000", 0.5, 0, 0, 0, 1, 0.25),
        color("Navy", "#000080", 0, 0, 0.5, 2.0 / 3.0, 1, 0.25),
        color("Olive", "#808000", 0.5, 0.5, 0, 1.0 / 6.0, 1, 0.25),
        color("Purple", "#800080", 0.5, 0, 0.5, 5.0 / 6.0, 1, 0.25),
        color("Red", "#FF0000", 1, 0, 0, 0, 1, 0.5),
        color("Silver", "#C0C0C0", 0.75, 0.75, 0.75, 0, 0, 0.75),
        color("Teal", "#008080", 0, 0.5, 0.5, 0.5, 1, 0.25),
        color("White", "#FFFFFF", 1, 1, 1, 0, 0, 1),
        color("Yellow", "#FFFF00", 1, 1, 0, 1.0 / 6.0, 1, 0.5),
    ]
}

/// ControlGallery TabbedPageDemo ItemsSource (Red/Green/Blue/Yellow).
public func ssMauiTabbedNamedColors() -> [Any?] {
    func color(_ name: String, _ hex: String, _ r: Double, _ g: Double, _ b: Double, _ h: Double, _ s: Double, _ l: Double) -> Any? {
        ssDict([
            (TalkDSLSymbol("name"), name),
            (TalkDSLSymbol("hex"), hex),
            (TalkDSLSymbol("color"), hex),
            (TalkDSLSymbol("red"), r),
            (TalkDSLSymbol("green"), g),
            (TalkDSLSymbol("blue"), b),
            (TalkDSLSymbol("hue"), h),
            (TalkDSLSymbol("saturation"), s),
            (TalkDSLSymbol("luminosity"), l),
        ])
    }
    return [
        color("Red", "#FF0000", 1, 0, 0, 0, 1, 0.5),
        color("Green", "#008000", 0, 0.5, 0, 1.0 / 3.0, 1, 0.25),
        color("Blue", "#0000FF", 0, 0, 1, 2.0 / 3.0, 1, 0.5),
        color("Yellow", "#FFFF00", 1, 1, 0, 1.0 / 6.0, 1, 0.5),
    ]
}

/// ControlGallery AnimalData.All — CarouselView / CollectionView seed.
public func ssMauiAnimals() -> [Any?] {
    func animal(_ name: String, _ location: String, _ image: String, _ details: String) -> Any? {
        ssDict([
            (TalkDSLSymbol("name"), name),
            (TalkDSLSymbol("location"), location),
            (TalkDSLSymbol("image"), image),
            (TalkDSLSymbol("details"), details)
        ])
    }
    return [
        animal("Monkey", "Africa, Asia & the Americas", "monkey.png", "There are more than 260 species of monkeys. Old World monkeys live in Africa and Asia, and New World monkeys from southern Mexico to South America."),
        animal("Gorilla", "Central Africa", "gorilla.png", "Gorillas are the largest living primates. They live in family groups led by a dominant adult male, known as a silverback."),
        animal("Orangutan", "Borneo & Sumatra", "orangutan.png", "Orangutans spend most of their lives in trees, more than any other great ape. Their name comes from Malay words meaning \"person of the forest\"."),
        animal("Lion", "Africa & India", "lion.png", "Lions live in social groups called prides. A lion's roar can be heard up to 8 kilometers away."),
        animal("Tiger", "Asia", "tiger.png", "Tigers are the largest living cat species. Like fingerprints, no two tigers have the same pattern of stripes."),
        animal("Elephant", "Africa & Asia", "elephant.png", "Elephants are the largest living land animals. They use their trunks to breathe, smell, drink, and pick things up."),
        animal("Giraffe", "Africa", "giraffe.png", "Giraffes are the tallest living land animals. Despite their long necks, they have seven neck vertebrae, the same number as humans."),
        animal("Zebra", "Africa", "zebra.png", "Every zebra has its own pattern of black and white stripes. Zebras live in herds and often graze alongside wildebeest."),
        animal("Giant panda", "China", "panda.png", "Giant pandas eat almost nothing but bamboo, and can spend more than 12 hours a day eating it."),
        animal("Koala", "Australia", "koala.png", "Koalas feed almost entirely on eucalyptus leaves, and sleep for up to 20 hours a day."),
        animal("Polar bear", "The Arctic", "polar_bear.png", "Polar bears have black skin under their thick, translucent fur. They mainly hunt seals from the sea ice."),
        animal("Penguin", "Southern Hemisphere", "penguin.png", "Penguins can't fly, but their flippers make them excellent swimmers. Almost all species live in the Southern Hemisphere."),
        animal("Kangaroo", "Australia", "kangaroo.png", "Kangaroos are marsupials that carry their young, called joeys, in a pouch. They move by hopping on their powerful hind legs."),
        animal("Sloth", "Central & South America", "sloth.png", "Sloths spend most of their lives hanging upside down in trees. They move so slowly that algae can grow in their fur."),
        animal("Flamingo", "Africa, Asia, Europe & the Americas", "flamingo.png", "Flamingos get their pink color from pigments in the algae and shrimp they eat. They often rest standing on one leg."),
        animal("Red fox", "Northern Hemisphere & Australia", "fox.png", "The red fox has the widest range of any wild carnivore. It lives across Europe, Asia, North America, and North Africa, and was introduced to Australia.")
    ]
}

/// ControlGallery SearchBarDemoPage — curated MAUI property name search (Live parity).
public func ssSearchMauiProperties(_ value: Any?) -> String {
    let q = ssAsString(value).trimmingCharacters(in: .whitespacesAndNewlines)
    if q.isEmpty { return "No .NET MAUI properties with the name of  were found" }
    let catalog: [(String, String, String)] = [
        ("VisualElement", "Margin", "Thickness"),
        ("View", "Margin", "Thickness"),
        ("BoxView", "Color", "Color"),
        ("CheckBox", "Color", "Color"),
        ("Spinner", "Color", "Color"),
        ("ActivityIndicator", "Color", "Color"),
        ("Label", "TextColor", "Color"),
        ("Button", "TextColor", "Color"),
        ("Entry", "TextColor", "Color"),
        ("Frame", "BorderColor", "Color"),
        ("ProgressBar", "ProgressColor", "Color")
    ]
    let hits = catalog.filter { $0.1 == q }
    if hits.isEmpty { return "No .NET MAUI properties with the name of \(q) were found" }
    var s = "The "
    for (i, hit) in hits.enumerated() {
        s += "\(hit.0) type defines a property named \(q) of type \(hit.2)"
        if i < hits.count - 1 { s += "; and the " }
    }
    s += "."
    return s
}

public func ssAsCurrency(_ value: Any?) -> String {
    let n = ssDouble(value)
    let fmt = NumberFormatter()
    fmt.numberStyle = .currency
    fmt.locale = Locale(identifier: "en_US")
    return fmt.string(from: NSNumber(value: n)) ?? "$0.00"
}

public func ssDoubleToIntRatio(_ value: Any?, _ ratio: Any?) -> Int {
    Int((ssDouble(value) * ssDouble(ratio)).rounded())
}

public func ssIncludesSubstring(_ haystack: Any?, _ needle: Any?) -> Bool {
    ssAsString(haystack).contains(ssAsString(needle))
}

public func ssIndexOf(_ collection: Any?, _ needle: Any?) -> Int {
    let list = ssCoerceList(collection)
    let want = ssAsString(needle)
    for (i, item) in list.enumerated() {
        if ssEq(item, needle) || ssAsString(item) == want { return i + 1 }
    }
    return 0
}

public func ssIndexOfSubstring(_ haystack: Any?, _ needle: Any?) -> Int {
    let text = ssAsString(haystack)
    let found = text.range(of: ssAsString(needle))
    guard let found else { return 0 }
    return text.distance(from: text.startIndex, to: found.lowerBound) + 1
}

public func ssTrim(_ value: Any?) -> String {
    ssAsString(value).trimmingCharacters(in: .whitespacesAndNewlines)
}

public func ssJsonEscape(_ value: Any?) -> String {
    var out = ""
    for c in ssAsString(value) {
        switch c {
        case "\\": out += "\\\\"
        case "\"": out += "\\\""
        case "\n": out += "\\n"
        case "\r": out += "\\r"
        case "\t": out += "\\t"
        default: out.append(c)
        }
    }
    return out
}

public func ssJsonField(_ json: Any?, _ field: Any?) -> String {
    let text = ssAsString(json)
    let marker = "\"\(ssAsString(field))\":\""
    guard let range = text.range(of: marker) else { return "" }
    var i = range.upperBound
    var out = ""
    while i < text.endIndex {
        let c = text[i]
        text.formIndex(after: &i)
        if c == "\\" && i < text.endIndex {
            let n = text[i]
            text.formIndex(after: &i)
            switch n {
            case "n": out.append("\n")
            case "r": out.append("\r")
            case "t": out.append("\t")
            case "\"": out.append("\"")
            case "\\": out.append("\\")
            default: out.append(n)
            }
            continue
        }
        if c == "\"" { break }
        out.append(c)
    }
    return out
}

public func ssLocalShortTime(_ value: Any?) -> String {
    let f = DateFormatter()
    f.timeStyle = .short
    f.dateStyle = .none
    return f.string(from: Date())
}

public func ssOsEnv(_ name: Any?) -> String {
    ProcessInfo.processInfo.environment[ssAsString(name)] ?? ""
}

public func ssMauiDefaultDevicePlatform() -> String {
    #if os(iOS)
    return "iOS"
    #elseif os(macOS)
    return "MacCatalyst"
    #else
    return "Android"
    #endif
}

public func ssCopyFromTo(_ value: Any?, _ start: Any?, _ endInclusive: Any?) -> String {
    let text = ssAsString(value)
    let chars = Array(text)
    var from = ssInt(start) - 1
    var to = ssInt(endInclusive)
    if from < 0 { from = 0 }
    if to > chars.count { to = chars.count }
    if to <= from || from >= chars.count { return "" }
    return String(chars[from..<to])
}

public func ssAsUppercase(_ value: Any?) -> String { ssAsString(value).uppercased() }
public func ssNot(_ value: Any?) -> Bool { !ssBool(value) }

public func ssHeadingDateString(_ value: Any?) -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US")
    f.dateFormat = "EEEE, MMM d"
    return f.string(from: Date())
}

public func ssTodayDateString(_ value: Any?) -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US_POSIX")
    f.dateFormat = "yyyy-MM-dd"
    return f.string(from: Date())
}

public func ssNowUniversalSortableString(_ value: Any?) -> String {
    let f = DateFormatter()
    f.locale = Locale(identifier: "en_US_POSIX")
    f.timeZone = TimeZone(secondsFromGMT: 0)
    f.dateFormat = "yyyy-MM-dd HH:mm:ss'Z'"
    return f.string(from: Date())
}

public func ssOr(_ lhs: Any?, _ rhs: Any?) -> Bool { ssBool(lhs) || ssBool(ssCallBlock(rhs)) }

public func ssAnd(_ lhs: Any?, _ rhs: Any?) -> Bool { ssBool(lhs) && ssBool(ssCallBlock(rhs)) }

public func ssInject(_ collection: Any?, _ initial: Any?, _ fn: Any?) -> Any? {
    var acc = initial
    for item in ssCoerceList(collection) {
        acc = ssCallBlock(fn, acc, item)
    }
    return acc
}

/// MAUI GridItemsLayout Span — chunk a flat list into groups of N.
public func ssInGroupsOf(_ collection: Any?, _ groupSize: Any?) -> [Any?] {
    let n = max(1, ssInt(groupSize))
    let list = ssCoerceList(collection)
    var groups: [Any?] = []
    var i = 0
    while i < list.count {
        var group: [Any?] = []
        var j = i
        while j < list.count && j < i + n {
            group.append(list[j])
            j += 1
        }
        groups.append(group)
        i += n
    }
    return groups
}

public func ssConcat(_ lhs: Any?, _ rhs: Any?) -> String {
    return ssAsString(lhs) + ssAsString(rhs)
}

public func ssAdd(_ lhs: Any?, _ rhs: Any?) -> Any {
    if let a = lhs as? Int, let b = rhs as? Int { return a + b }
    return ssDouble(lhs) + ssDouble(rhs)
}

public func ssSub(_ lhs: Any?, _ rhs: Any?) -> Any {
    if let a = lhs as? Int, let b = rhs as? Int { return a - b }
    return ssDouble(lhs) - ssDouble(rhs)
}

public func ssMul(_ lhs: Any?, _ rhs: Any?) -> Any {
    if let a = lhs as? Int, let b = rhs as? Int { return a * b }
    return ssDouble(lhs) * ssDouble(rhs)
}

public func ssDiv(_ lhs: Any?, _ rhs: Any?) -> Any {
    let r = ssDouble(rhs)
    if r == 0.0 { return 0.0 }
    return ssDouble(lhs) / r
}

public func ssIntDiv(_ lhs: Any?, _ rhs: Any?) -> Any {
    let r = ssDouble(rhs)
    if r == 0.0 { return 0 }
    if let a = lhs as? Int, let b = rhs as? Int { return a / b }
    return Int(floor(ssDouble(lhs) / r))
}

public func ssMod(_ lhs: Any?, _ rhs: Any?) -> Any {
    let r = ssDouble(rhs)
    if r == 0.0 { return 0 }
    if let a = lhs as? Int, let b = rhs as? Int { return a % b }
    return ssDouble(lhs).truncatingRemainder(dividingBy: r)
}

public func ssIfNil(_ value: Any?, _ nilBlock: Any?) -> Any? {
    return value == nil ? ssCallBlock(nilBlock) : value
}

public func ssIfNotNil(_ value: Any?, _ notNilBlock: Any?) -> Any? {
    return value == nil ? nil : ssCallBlock(notNilBlock, value)
}

public func ssIfNilIfNotNil(_ value: Any?, _ nilBlock: Any?, _ notNilBlock: Any?) -> Any? {
    return value == nil ? ssCallBlock(nilBlock) : ssCallBlock(notNilBlock, value)
}

public func ssEq(_ lhs: Any?, _ rhs: Any?) -> Bool {
    if lhs == nil && rhs == nil { return true }
    if let a = lhs as? TalkDSLOption, let b = rhs as? TalkDSLOption {
        if a.isSome != b.isSome { return false }
        return !a.isSome || ssEq(a.value, b.value)
    }
    if let a = lhs as? TalkDSLResult, let b = rhs as? TalkDSLResult {
        if a.isOk != b.isOk { return false }
        return a.isOk ? ssEq(a.value, b.value) : ssEq(a.error, b.error)
    }
    if let a = lhs as? TalkDSLSymbol, let b = rhs as? TalkDSLSymbol { return a == b }
    if let a = lhs as? String, let b = rhs as? String { return a == b }
    if let a = lhs as? Int, let b = rhs as? Int { return a == b }
    if let a = lhs as? Double, let b = rhs as? Double { return a == b }
    if let a = lhs as? Int, let b = rhs as? Double { return Double(a) == b }
    if let a = lhs as? Double, let b = rhs as? Int { return a == Double(b) }
    if let a = lhs as? Bool, let b = rhs as? Bool { return a == b }
    if let a = lhs as AnyObject?, let b = rhs as AnyObject?, a === b { return true }
    return ssAsString(lhs) == ssAsString(rhs)
}

public func ssLt(_ lhs: Any?, _ rhs: Any?) -> Bool { ssDouble(lhs) < ssDouble(rhs) }
public func ssGt(_ lhs: Any?, _ rhs: Any?) -> Bool { ssDouble(lhs) > ssDouble(rhs) }
public func ssLe(_ lhs: Any?, _ rhs: Any?) -> Bool { ssDouble(lhs) <= ssDouble(rhs) }
public func ssGe(_ lhs: Any?, _ rhs: Any?) -> Bool { ssDouble(lhs) >= ssDouble(rhs) }

@discardableResult
public func ssCallBlock(_ block: Any?) -> Any? {
    if let opt = block as? TalkDSLOption { return opt.isSome ? opt.value : nil }
    if let res = block as? TalkDSLResult { return res.isOk ? res.value : nil }
    if let fn = block as? () -> Any? { return fn() }
    if let fn = block as? (Any?) -> Any? { return fn(nil) }
    return block
}

@discardableResult
public func ssCallBlock(_ block: Any?, _ arg: Any?) -> Any? {
    if let fn = block as? (Any?) -> Any? { return fn(arg) }
    if let fn = block as? () -> Any? { return fn() }
    return block
}

@discardableResult
public func ssCallBlock(_ block: Any?, _ arg1: Any?, _ arg2: Any?) -> Any? {
    if let fn = block as? (Any?, Any?) -> Any? { return fn(arg1, arg2) }
    if let fn = block as? (Any?) -> Any? { return fn(arg1) }
    if let fn = block as? () -> Any? { return fn() }
    return block
}

public func ssMatch(_ subject: Any?, _ cases: [(Any?, Any?)]) -> Any? {
    if let opt = subject as? TalkDSLOption {
        let tag = opt.isSome ? "some" : "none"
        for (pattern, branch) in cases {
            if let sym = pattern as? TalkDSLSymbol, sym.name == tag {
                return opt.isSome ? ssCallBlock(branch, opt.value) : ssCallBlock(branch)
            }
        }
    } else if let res = subject as? TalkDSLResult {
        let tag = res.isOk ? "ok" : "error"
        for (pattern, branch) in cases {
            if let sym = pattern as? TalkDSLSymbol, sym.name == tag {
                return res.isOk ? ssCallBlock(branch, res.value) : ssCallBlock(branch, res.error)
            }
        }
    }
    var wildcard: Any? = nil
    for (pattern, branch) in cases {
        if let sym = pattern as? TalkDSLSymbol, sym.name == "_" {
            wildcard = branch
            continue
        }
        if ssEq(subject, pattern) {
            return ssCallBlock(branch, subject)
        }
    }
    return wildcard != nil ? ssCallBlock(wildcard, subject) : nil
}

// MARK: - TalkDSL F#-Style Monads & Computation Expressions

public final class TalkDSLOption: CustomStringConvertible {
    public let isSome: Bool
    public let value: Any?
    public static let none = TalkDSLOption(isSome: false, value: nil)
    private init(isSome: Bool, value: Any?) { self.isSome = isSome; self.value = value }
    public static func some(_ value: Any?) -> TalkDSLOption { TalkDSLOption(isSome: true, value: value) }
    public static func ofNullable(_ value: Any?) -> TalkDSLOption { value == nil ? .none : .some(value) }
    public var description: String { isSome ? "Some(\(ssAsString(value)))" : "None" }
}

public final class TalkDSLResult: CustomStringConvertible {
    public let isOk: Bool
    public let value: Any?
    public let error: Any?
    private init(isOk: Bool, value: Any?, error: Any?) { self.isOk = isOk; self.value = value; self.error = error }
    public static func ok(_ value: Any?) -> TalkDSLResult { TalkDSLResult(isOk: true, value: value, error: nil) }
    public static func error(_ err: Any?) -> TalkDSLResult { TalkDSLResult(isOk: false, value: nil, error: err) }
    public var description: String { isOk ? "Ok(\(ssAsString(value)))" : "Error(\(ssAsString(error)))" }
}

open class ComputationBuilder: TalkDSLObject {
    public override init() { super.init() }
    open func bind(_ m: Any?, `do` fn: Any?) -> Any? { return ssCallBlock(fn, m) }
    open func `return`(_ value: Any?) -> Any? { return value }
    open func returnFrom(_ m: Any?) -> Any? { return m }
    open func zero() -> Any? { return nil }
    open func yield(_ value: Any?) -> Any? { return self.`return`(value) }
    open func yieldFrom(_ m: Any?) -> Any? { return self.returnFrom(m) }
    open func combine(_ first: Any?, with secondBlock: Any?) -> Any? {
        return self.bind(first, do: { (_: Any?) -> Any? in ssCallBlock(secondBlock) })
    }
    open func `for`(_ collection: Any?, do bodyBlock: Any?) -> Any? {
        let items = ssCoerceList(collection)
        var acc: Any? = self.zero()
        for item in items {
            acc = self.combine(acc, with: { () -> Any? in ssCallBlock(bodyBlock, item) })
        }
        return acc
    }
    open func merge(_ first: Any?, with second: Any?, do fn: Any?) -> Any? {
        return self.bind(first, do: { (a: Any?) -> Any? in
            self.bind(second, do: { (b: Any?) -> Any? in ssCallBlock(fn, a, b) })
        })
    }
}

open class OptionBuilder: ComputationBuilder {
    public static let shared = OptionBuilder()
    public override init() { super.init() }
    open override func bind(_ m: Any?, `do` fn: Any?) -> Any? {
        let opt = ssCoerceOption(m)
        return opt.isSome ? ssCallBlock(fn, opt.value) : TalkDSLOption.none
    }
    open override func `return`(_ value: Any?) -> Any? { return TalkDSLOption.some(value) }
    open override func returnFrom(_ m: Any?) -> Any? { return ssCoerceOption(m) }
    open override func zero() -> Any? { return TalkDSLOption.none }
    open override func combine(_ first: Any?, with secondBlock: Any?) -> Any? {
        let opt = ssCoerceOption(first)
        return opt.isSome ? opt : ssCallBlock(secondBlock)
    }
    open override func merge(_ first: Any?, with second: Any?, `do` fn: Any?) -> Any? {
        let o1 = ssCoerceOption(first)
        let o2 = ssCoerceOption(second)
        return (o1.isSome && o2.isSome) ? ssCallBlock(fn, o1.value, o2.value) : TalkDSLOption.none
    }
    open override func `for`(_ collection: Any?, `do` bodyBlock: Any?) -> Any? {
        var last: Any? = TalkDSLOption.some(nil)
        for item in ssCoerceList(collection) {
            let step = ssCallBlock(bodyBlock, item)
            if let o = step as? TalkDSLOption, !o.isSome { return TalkDSLOption.none }
            last = step
        }
        return last
    }
}

open class ResultBuilder: ComputationBuilder {
    public static let shared = ResultBuilder()
    public override init() { super.init() }
    open override func bind(_ m: Any?, `do` fn: Any?) -> Any? {
        let res = ssCoerceResult(m)
        return res.isOk ? ssCallBlock(fn, res.value) : res
    }
    open override func `return`(_ value: Any?) -> Any? { return TalkDSLResult.ok(value) }
    open override func returnFrom(_ m: Any?) -> Any? { return ssCoerceResult(m) }
    open override func zero() -> Any? { return TalkDSLResult.ok(nil) }
    open override func combine(_ first: Any?, with secondBlock: Any?) -> Any? {
        if let r = first as? TalkDSLResult, !r.isOk { return r }
        return ssCallBlock(secondBlock)
    }
    open override func merge(_ first: Any?, with second: Any?, `do` fn: Any?) -> Any? {
        let r1 = ssCoerceResult(first)
        let r2 = ssCoerceResult(second)
        if !r1.isOk { return r1 }
        if !r2.isOk { return r2 }
        return ssCallBlock(fn, r1.value, r2.value)
    }
    open override func `for`(_ collection: Any?, `do` bodyBlock: Any?) -> Any? {
        var last: Any? = TalkDSLResult.ok(nil)
        for item in ssCoerceList(collection) {
            let step = ssCallBlock(bodyBlock, item)
            if let r = step as? TalkDSLResult, !r.isOk { return r }
            last = step
        }
        return last
    }
}

open class ListBuilder: ComputationBuilder {
    public static let shared = ListBuilder()
    public override init() { super.init() }
    open override func bind(_ m: Any?, `do` fn: Any?) -> Any? { return ssFlatMap(m, fn) }
    open override func `return`(_ value: Any?) -> Any? { return [Any?]([value]) }
    open override func returnFrom(_ m: Any?) -> Any? { return ssCoerceList(m) }
    open override func zero() -> Any? { return [Any?]() }
    open override func yield(_ value: Any?) -> Any? { return [Any?]([value]) }
    open override func yieldFrom(_ m: Any?) -> Any? { return ssCoerceList(m) }
    open override func combine(_ first: Any?, with secondBlock: Any?) -> Any? {
        return ssListConcat(first, ssCallBlock(secondBlock))
    }
    open override func `for`(_ collection: Any?, `do` bodyBlock: Any?) -> Any? { return ssFlatMap(collection, bodyBlock) }
    open override func merge(_ first: Any?, with second: Any?, `do` fn: Any?) -> Any? {
        var acc: [Any?] = []
        let list2 = ssCoerceList(second)
        for a in ssCoerceList(first) {
            for b in list2 {
                let mapped = ssCallBlock(fn, a, b)
                if let seq = mapped as? [Any?] { acc.append(contentsOf: seq) }
                else if mapped != nil { acc.append(mapped) }
            }
        }
        return acc
    }
}

public func ssCoerceOption(_ value: Any?) -> TalkDSLOption {
    if let o = value as? TalkDSLOption { return o }
    return value == nil ? .none : .some(value)
}

public func ssCoerceResult(_ value: Any?) -> TalkDSLResult {
    if let r = value as? TalkDSLResult { return r }
    return .ok(value)
}

public func ssCoerceList(_ value: Any?) -> [Any?] {
    if let arr = value as? [Any?] { return arr }
    if value == nil { return [] }
    return [value]
}

public func ssMonadBind(_ builder: Any?, _ m: Any?, _ fn: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.bind(m, do: fn) }
    return ssCallBlock(fn, m)
}

public func ssMonadReturn(_ builder: Any?, _ value: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.`return`(value) }
    return value
}

public func ssMonadReturnFrom(_ builder: Any?, _ m: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.returnFrom(m) }
    return m
}

public func ssMonadZero(_ builder: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.zero() }
    return nil
}

public func ssMonadYield(_ builder: Any?, _ value: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.yield(value) }
    return value
}

public func ssMonadYieldFrom(_ builder: Any?, _ m: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.yieldFrom(m) }
    return m
}

public func ssMonadCombine(_ builder: Any?, _ first: Any?, _ secondBlock: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.combine(first, with: secondBlock) }
    return ssCallBlock(secondBlock)
}

public func ssMonadFor(_ builder: Any?, _ collection: Any?, _ bodyBlock: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.`for`(collection, do: bodyBlock) }
    return nil
}

public func ssMonadMerge(_ builder: Any?, _ first: Any?, _ second: Any?, _ fn: Any?) -> Any? {
    if let b = builder as? ComputationBuilder { return b.merge(first, with: second, do: fn) }
    return ssCallBlock(fn, first, second)
}

public func ssIsSome(_ x: Any?) -> Bool { (x as? TalkDSLOption)?.isSome ?? false }
public func ssIsNone(_ x: Any?) -> Bool { (x as? TalkDSLOption).map { !$0.isSome } ?? (x == nil) }
public func ssIsOk(_ x: Any?) -> Bool { (x as? TalkDSLResult)?.isOk ?? false }
public func ssIsError(_ x: Any?) -> Bool { (x as? TalkDSLResult).map { !$0.isOk } ?? false }
public func ssErrorValue(_ x: Any?) -> Any? { (x as? TalkDSLResult)?.error }

public func ssDefaultValue(_ x: Any?, _ fallback: Any?) -> Any? {
    if let o = x as? TalkDSLOption { return o.isSome ? o.value : fallback }
    if let r = x as? TalkDSLResult { return r.isOk ? r.value : fallback }
    return x ?? fallback
}

public func ssDefaultWith(_ x: Any?, _ fn: Any?) -> Any? {
    if let o = x as? TalkDSLOption { return o.isSome ? o.value : ssCallBlock(fn) }
    if let r = x as? TalkDSLResult { return r.isOk ? r.value : ssCallBlock(fn, r.error) }
    return x ?? ssCallBlock(fn)
}

public func ssMap(_ x: Any?, _ fn: Any?) -> Any? {
    if let o = x as? TalkDSLOption { return o.isSome ? TalkDSLOption.some(ssCallBlock(fn, o.value)) : TalkDSLOption.none }
    if let r = x as? TalkDSLResult { return r.isOk ? TalkDSLResult.ok(ssCallBlock(fn, r.value)) : r }
    if let arr = x as? [Any?] { return arr.map { ssCallBlock(fn, $0) } }
    return x
}

public func ssMapError(_ x: Any?, _ fn: Any?) -> Any? {
    if let r = x as? TalkDSLResult { return r.isOk ? r : TalkDSLResult.error(ssCallBlock(fn, r.error)) }
    return x
}

public func ssBind(_ x: Any?, _ fn: Any?) -> Any? {
    if let o = x as? TalkDSLOption { return o.isSome ? ssCoerceOption(ssCallBlock(fn, o.value)) : TalkDSLOption.none }
    if let r = x as? TalkDSLResult { return r.isOk ? ssCoerceResult(ssCallBlock(fn, r.value)) : r }
    if let arr = x as? [Any?] { return ssFlatMap(arr, fn) }
    return x
}

public func ssFilter(_ x: Any?, _ fn: Any?) -> Any? {
    if let o = x as? TalkDSLOption { return (o.isSome && ssBool(ssCallBlock(fn, o.value))) ? o : TalkDSLOption.none }
    if let arr = x as? [Any?] { return arr.filter { ssBool(ssCallBlock(fn, $0)) } }
    return x
}

public func ssMatchSomeNone(_ x: Any?, _ someFn: Any?, _ noneFn: Any?) -> Any? {
    let o = ssCoerceOption(x)
    return o.isSome ? ssCallBlock(someFn, o.value) : ssCallBlock(noneFn)
}

public func ssMatchOkError(_ x: Any?, _ okFn: Any?, _ errFn: Any?) -> Any? {
    let r = ssCoerceResult(x)
    return r.isOk ? ssCallBlock(okFn, r.value) : ssCallBlock(errFn, r.error)
}

public func ssCollect(_ x: Any?, _ fn: Any?) -> [Any?] {
    return ssCoerceList(x).map { ssCallBlock(fn, $0) }
}

public func ssSelect(_ x: Any?, _ fn: Any?) -> [Any?] {
    return ssCoerceList(x).filter { ssBool(ssCallBlock(fn, $0)) }
}

public func ssFlatMap(_ x: Any?, _ fn: Any?) -> [Any?] {
    var acc: [Any?] = []
    for item in ssCoerceList(x) {
        let mapped = ssCallBlock(fn, item)
        if let seq = mapped as? [Any?] { acc.append(contentsOf: seq) }
        else if mapped != nil { acc.append(mapped) }
    }
    return acc
}

public func ssListConcat(_ first: Any?, _ second: Any?) -> [Any?] {
    var acc = ssCoerceList(first)
    if let seq = second as? [Any?] { acc.append(contentsOf: seq) }
    else if second != nil { acc.append(second) }
    return acc
}

public func ss_calculate_tax(_ amount: Any?, _ taxRate: Any?) -> Double {
    let raw = ssDouble(amount) * (1.0 + ssDouble(taxRate))
    return (raw * 100.0).rounded() / 100.0
}

#if !canImport(SwiftCryptoKitWrapper)
public class BiometricVault: NSObject {
    public override init() { super.init() }
    public func sealSecret(_ plainText: String, keySeed: String) -> String {
        return "sealed:\(plainText):\(keySeed)"
    }
}
#endif

public class OfflineSyncEngine: NSObject {
    public let endpointUrl: String
    public init(endpointUrl: String = "https://api.example.com") {
        self.endpointUrl = endpointUrl
        super.init()
    }
    public func enqueueRecord(entityId: Any?, payloadJson: Any?) -> String {
        return "enqueued:\(ssAsString(entityId)):\(ssAsString(payloadJson))"
    }
}

public struct TalkDSLTaskError: Error, CustomStringConvertible, @unchecked Sendable {
    public let errorValue: Any?
    public init(_ errorValue: Any?) { self.errorValue = errorValue }
    public var description: String { ssAsString(errorValue) }
}

public final class TalkDSLTask: @unchecked Sendable, CustomStringConvertible {
    public let handle: _Concurrency.Task<Any?, Error>

    public init(_ handle: _Concurrency.Task<Any?, Error>) {
        self.handle = handle
    }

    public static func resolved(_ value: Any?) -> TalkDSLTask {
        return TalkDSLTask(_Concurrency.Task { return value })
    }

    public static func rejected(_ error: Any?) -> TalkDSLTask {
        return TalkDSLTask(_Concurrency.Task { throw TalkDSLTaskError(error) })
    }

    public static func delay(_ ms: Any?) -> TalkDSLTask {
        let millis = max(0, ssInt(ms))
        return TalkDSLTask(_Concurrency.Task.detached {
            try await _Concurrency.Task.sleep(nanoseconds: UInt64(millis) * 1_000_000)
            return nil
        })
    }

    public static func run(_ block: Any?) -> TalkDSLTask {
        return TalkDSLTask(_Concurrency.Task.detached {
            try _Concurrency.Task.checkCancellation()
            return ssCallBlock(block)
        })
    }

    public static func all(_ items: Any?) -> TalkDSLTask {
        let list = ssCoerceList(items)
        return TalkDSLTask(_Concurrency.Task.detached {
            var results: [Any?] = []
            for item in list {
                try _Concurrency.Task.checkCancellation()
                if let t = item as? TalkDSLTask {
                    results.append(try await t.handle.value)
                } else {
                    results.append(item)
                }
            }
            return results
        })
    }

    public func then(_ block: Any?) -> TalkDSLTask {
        let parent = self.handle
        return TalkDSLTask(_Concurrency.Task.detached {
            let val = try await parent.value
            try _Concurrency.Task.checkCancellation()
            let next = ssCallBlock(block, val)
            if let nested = next as? TalkDSLTask {
                return try await nested.handle.value
            }
            return next
        })
    }

    public func catchError(_ errorBlock: Any?) -> TalkDSLTask {
        let parent = self.handle
        return TalkDSLTask(_Concurrency.Task.detached {
            do {
                return try await parent.value
            } catch is CancellationError {
                throw CancellationError()
            } catch {
                try _Concurrency.Task.checkCancellation()
                let errVal = TalkDSLTask.unwrapError(error)
                let recovered = ssCallBlock(errorBlock, errVal)
                if let nested = recovered as? TalkDSLTask {
                    return try await nested.handle.value
                }
                return recovered
            }
        })
    }

    public func finally(_ cleanupBlock: Any?) -> TalkDSLTask {
        let parent = self.handle
        return TalkDSLTask(_Concurrency.Task.detached {
            defer { _ = ssCallBlock(cleanupBlock) }
            return try await parent.value
        })
    }

    public func cancel() {
        handle.cancel()
    }

    public func awaitValue() -> Any? {
        let sem = DispatchSemaphore(value: 0)
        final class Box: @unchecked Sendable { var value: Any? = nil }
        let box = Box()
        let h = self.handle
        _Concurrency.Task.detached {
            box.value = try? await h.value
            sem.signal()
        }
        sem.wait()
        return box.value
    }

    public static func unwrapError(_ error: Error) -> Any? {
        if let ste = error as? TalkDSLTaskError {
            return ste.errorValue ?? ste.description
        }
        return error.localizedDescription
    }

    public var description: String { "a Task" }
}

public enum TalkDSLHttp {
    public static func get(_ urlObj: Any?) -> TalkDSLTask {
        let urlStr = ssAsString(urlObj)
        return TalkDSLTask(_Concurrency.Task.detached {
            guard let url = URL(string: urlStr) else {
                throw TalkDSLTaskError("Invalid URL: \(urlStr)")
            }
            let (data, response) = try await URLSession.shared.data(from: url)
            if let http = response as? HTTPURLResponse, http.statusCode >= 400 {
                throw TalkDSLTaskError("HTTP \(http.statusCode) (\(urlStr))")
            }
            return String(data: data, encoding: .utf8) ?? ""
        })
    }

    public static func getBytes(_ urlObj: Any?) -> TalkDSLTask {
        let urlStr = ssAsString(urlObj)
        return TalkDSLTask(_Concurrency.Task.detached {
            guard let url = URL(string: urlStr) else {
                throw TalkDSLTaskError("Invalid URL: \(urlStr)")
            }
            let (data, response) = try await URLSession.shared.data(from: url)
            if let http = response as? HTTPURLResponse, http.statusCode >= 400 {
                throw TalkDSLTaskError("HTTP \(http.statusCode) (\(urlStr))")
            }
            return data.base64EncodedString()
        })
    }

    public static func post(_ urlObj: Any?, _ headersObj: Any?, _ bodyObj: Any?) -> TalkDSLTask {
        let urlStr = ssAsString(urlObj)
        let body = ssAsString(bodyObj)
        return TalkDSLTask(_Concurrency.Task.detached {
            guard let url = URL(string: urlStr) else {
                throw TalkDSLTaskError("Invalid URL: \(urlStr)")
            }
            var request = URLRequest(url: url)
            request.httpMethod = "POST"
            request.timeoutInterval = 90
            request.setValue("application/json", forHTTPHeaderField: "Content-Type")
            if let headers = headersObj as? [String: Any?] {
                for (name, value) in headers {
                    if name.caseInsensitiveCompare("Content-Type") == .orderedSame { continue }
                    request.setValue(ssAsString(value), forHTTPHeaderField: name)
                }
            }
            request.httpBody = body.data(using: .utf8)
            let (data, response) = try await URLSession.shared.data(for: request)
            if let http = response as? HTTPURLResponse, http.statusCode >= 400 {
                let text = String(data: data, encoding: .utf8) ?? ""
                throw TalkDSLTaskError("HTTP \(http.statusCode) \(text)")
            }
            return String(data: data, encoding: .utf8) ?? ""
        })
    }
}

public indirect enum TalkDSLCmd: @unchecked Sendable, CustomStringConvertible {
    case none
    case ofMsg(Any?)
    case delay(ms: Int, key: String?, msg: Any?)
    case batch([TalkDSLCmd])
    case cancel(String)
    case animate(String)
    case swipe(key: String, position: Int)
    case runTask(task: TalkDSLTask, key: String?, onSuccess: Any?, onError: Any?)
    case runBlock(work: Any?, key: String?, onSuccess: Any?, onError: Any?)

    public static func fromDelay(_ ms: Any?, key: Any? = nil, msg: Any?) -> TalkDSLCmd {
        let k: String? = key == nil ? nil : ssKeyString(key)
        return .delay(ms: max(0, ssInt(ms)), key: k, msg: msg)
    }

    public static func fromRun(_ work: Any?, key: Any? = nil, onSuccess: Any?, onError: Any?) -> TalkDSLCmd {
        let k: String? = key == nil ? nil : ssKeyString(key)
        return .runBlock(work: work, key: k, onSuccess: onSuccess, onError: onError)
    }

    public static func fromBatch(_ items: Any?) -> TalkDSLCmd {
        let cmds = ssCoerceList(items).compactMap { $0 as? TalkDSLCmd }
        return cmds.isEmpty ? .none : .batch(cmds)
    }

    public static func fromCancel(_ key: Any?) -> TalkDSLCmd {
        return .cancel(ssKeyString(key))
    }

    public static func fromAnimate(_ key: Any?) -> TalkDSLCmd {
        return .animate(ssKeyString(key))
    }

    public static func fromSwipe(_ key: Any?, _ position: Any?) -> TalkDSLCmd {
        return .swipe(key: ssKeyString(key), position: ssInt(position))
    }

    public var description: String {
        switch self {
        case .none: return "Cmd none"
        case .ofMsg(let m): return "Cmd ofMsg: \(ssAsString(m))"
        case .delay(let ms, _, _): return "Cmd delay: \(ms)"
        case .batch(let c): return "Cmd batch: (\(c.count))"
        case .cancel(let k): return "Cmd cancel: #\(k)"
        case .animate(let k): return "Cmd animate: #\(k)"
        case .swipe(let k, let p): return "Cmd swipe: #\(k) to: \(p)"
        case .runTask(_, let k, _, _): return k == nil ? "Cmd task" : "Cmd task(#\(k!))"
        case .runBlock(_, let k, _, _): return k == nil ? "Cmd run" : "Cmd run(#\(k!))"
        }
    }
}

public indirect enum TalkDSLSub: @unchecked Sendable, CustomStringConvertible {
    case none
    case batch([TalkDSLSub])
    case every(key: String, ms: Int, msg: Any?)

    public static func fromBatch(_ items: Any?) -> TalkDSLSub {
        let subs = ssCoerceList(items).compactMap { $0 as? TalkDSLSub }
        return subs.isEmpty ? .none : .batch(subs)
    }

    public static func fromEvery(_ key: Any?, ms: Any?, msg: Any?) -> TalkDSLSub {
        let rawKey = ssKeyString(key)
        let k = rawKey.isEmpty ? "__sub_every" : rawKey
        return .every(key: k, ms: max(10, ssInt(ms)), msg: msg)
    }

    public func flattenByKey() -> [String: (ms: Int, msg: Any?)] {
        var acc: [String: (ms: Int, msg: Any?)] = [:]
        func collect(_ s: TalkDSLSub) {
            switch s {
            case .none:
                break
            case .batch(let list):
                for child in list { collect(child) }
            case .every(let key, let ms, let msg):
                acc[key] = (ms, msg)
            }
        }
        collect(self)
        return acc
    }

    public var description: String {
        switch self {
        case .none: return "Sub none"
        case .batch(let list): return "Sub batch: (\(list.count))"
        case .every(let k, let ms, let m): return "Sub key: #\(k) every: \(ms) dispatch: \(ssAsString(m))"
        }
    }
}

public struct TalkDSLTransition: @unchecked Sendable {
    public let model: Any?
    public let cmd: TalkDSLCmd

    public init(_ model: Any?, _ cmd: TalkDSLCmd) {
        self.model = model
        self.cmd = cmd
    }

    public static func unwrap(_ value: Any?) -> (Any?, TalkDSLCmd) {
        if let t = value as? TalkDSLTransition {
            return (t.model, t.cmd)
        }
        return (value, .none)
    }
}

public func ssWithCmd(_ model: Any?, _ cmd: Any?) -> TalkDSLTransition {
    return TalkDSLTransition(model, (cmd as? TalkDSLCmd) ?? .none)
}

public func ssTaskThen(_ task: Any?, _ fn: Any?) -> TalkDSLTask {
    let t = (task as? TalkDSLTask) ?? TalkDSLTask.resolved(task)
    return t.then(fn)
}

public func ssTaskCatch(_ task: Any?, _ fn: Any?) -> TalkDSLTask {
    let t = (task as? TalkDSLTask) ?? TalkDSLTask.resolved(task)
    return t.catchError(fn)
}

public func ssTaskFinally(_ task: Any?, _ fn: Any?) -> TalkDSLTask {
    let t = (task as? TalkDSLTask) ?? TalkDSLTask.resolved(task)
    return t.finally(fn)
}

@discardableResult
public func ssTaskCancel(_ task: Any?) -> Any? {
    if let t = task as? TalkDSLTask { t.cancel() }
    return task
}

public func ssTaskAwait(_ task: Any?) -> Any? {
    if let t = task as? TalkDSLTask { return t.awaitValue() }
    return task
}

public func ssTaskToCmd(_ task: Any?, _ key: Any?, _ onSuccess: Any?, _ onError: Any?) -> TalkDSLCmd {
    let t = (task as? TalkDSLTask) ?? TalkDSLTask.resolved(task)
    let keyStr: String? = key == nil ? nil : ssKeyString(key)
    return .runTask(task: t, key: keyStr, onSuccess: onSuccess, onError: onError)
}

#if canImport(SwiftUI)
/// Bridges `Cmd animate:` → views with matching `animationKey:` (Live / Compose parity).
/// Kinds include scale/fade and MAUI NavigationPage `slideInFromRight` / `slideInFromLeft`.
enum TalkDSLAnimChrome {
    private static var pending: Set<String> = []
    private static var handlers: [String: (String) -> Void] = [:]

    static func play(key: String) {
        if let handler = handlers[key] {
            handler(key)
        } else {
            pending.insert(key)
        }
    }

    static func register(key: String, handler: @escaping (String) -> Void) {
        handlers[key] = handler
        if pending.remove(key) != nil {
            handler(key)
        }
    }

    static func unregister(key: String) {
        handlers.removeValue(forKey: key)
    }
}

/// Bridges `Cmd swipe:to:` → keyed carousel (same path as a finger page swipe).
enum TalkDSLSwipeChrome {
    private static var pending: [String: Int] = [:]
    private static var handlers: [String: (Int) -> Void] = [:]

    static func play(key: String, position: Int) {
        if let handler = handlers[key] {
            handler(position)
        } else {
            pending[key] = position
        }
    }

    static func register(key: String, handler: @escaping (Int) -> Void) {
        handlers[key] = handler
        if let pos = pending.removeValue(forKey: key) {
            handler(pos)
        }
    }

    static func unregister(key: String) {
        handlers.removeValue(forKey: key)
        pending.removeValue(forKey: key)
    }
}

/// Unwrap nested HorizontalStack from animalCards so pager indexes cards.
private func ssFlattenCarouselPages(_ node: TalkDSLWidget) -> [TalkDSLWidget] {
    var pages = node.children
    while pages.count == 1 {
        let only = pages[0]
        if only.kind == "HorizontalStack" || only.kind == "VerticalStack" {
            pages = only.children
        } else {
            break
        }
    }
    return pages
}

private func ssCarouselPageForPosition(_ position: Int, _ dotCount: Int, _ pageCount: Int) -> Int {
    guard pageCount > 0 else { return 0 }
    if dotCount <= 0 || dotCount >= pageCount {
        return max(0, min(pageCount - 1, position))
    }
    if position <= 0 { return 0 }
    if position >= dotCount - 1 { return pageCount - 1 }
    return Int((Double(position) * Double(pageCount - 1) / Double(dotCount - 1)).rounded())
}

/// HOST_PARITY: TabBarSelectionSlide — MAUI Mac Catalyst floating capsule; selection thumb slides.
private struct SsTabBar: View {
    let node: TalkDSLWidget
    private var items: [Any?] {
        if let list = node.props["items"] as? [Any?] { return list }
        return []
    }
    private var selectedName: String { ssAsString(node.props["selectedItem"] ?? "") }
    private var selectedColor: Color { ssColor(node.props["selectedColor"] ?? "#512BD4") ?? Color.purple }
    private var labelColor: Color { Color(red: 23/255, green: 21/255, blue: 31/255) }
    private var onSelect: Any? { node.props["onSelect"] }

    private func tabName(_ item: Any?) -> String {
        if let dict = item as? [AnyHashable: Any], let n = dict[TalkDSLSymbol("name")] ?? dict["name"] {
            return ssAsString(n)
        }
        return ssAsString(item)
    }

    var body: some View {
        HStack(spacing: 0) {
            ForEach(Array(items.enumerated()), id: \.offset) { _, item in
                let name = tabName(item)
                let selected = name == selectedName
                Button {
                    _ = ssCallBlock(onSelect, item)
                } label: {
                    VStack(spacing: 2) {
                        Text("\u{ef4a}")
                            .font(.custom("MaterialIcons", size: 22))
                            .foregroundStyle(selected ? selectedColor : labelColor)
                        Text(name)
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundStyle(labelColor)
                    }
                    .frame(width: 76)
                    .padding(.vertical, 6)
                    .background(
                        Capsule()
                            .fill(selected ? Color(red: 228/255, green: 225/255, blue: 235/255) : Color.clear)
                            .animation(.easeInOut(duration: 0.32), value: selectedName)
                    )
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.horizontal, 8)
        .padding(.vertical, 6)
        .background(
            Capsule()
                .fill(Color(red: 245/255, green: 243/255, blue: 249/255))
                .overlay(Capsule().stroke(Color(red: 227/255, green: 224/255, blue: 236/255), lineWidth: 1))
        )
        .frame(maxWidth: .infinity)
        .padding(.horizontal, 14)
        .padding(.top, 8)
        .padding(.bottom, 14)
    }
}

/// HOST_PARITY: WebViewSource & WebViewLocalAssetWasm — MAUI WebView / BlazorWebView (WKWebView + asset:// WASM scheme).
#if canImport(WebKit) && canImport(UIKit)
private final class SsAssetSchemeHandler: NSObject, WKURLSchemeHandler {
    private static func mimeType(for path: String) -> String {
        let lower = path.lowercased()
        if lower.hasSuffix(".wasm") { return "application/wasm" }
        if lower.hasSuffix(".js") || lower.hasSuffix(".mjs") { return "application/javascript; charset=utf-8" }
        if lower.hasSuffix(".css") { return "text/css; charset=utf-8" }
        if lower.hasSuffix(".html") || lower.hasSuffix(".htm") { return "text/html; charset=utf-8" }
        if lower.hasSuffix(".json") { return "application/json; charset=utf-8" }
        if lower.hasSuffix(".svg") { return "image/svg+xml" }
        if lower.hasSuffix(".png") { return "image/png" }
        if lower.hasSuffix(".jpg") || lower.hasSuffix(".jpeg") { return "image/jpeg" }
        if lower.hasSuffix(".ico") { return "image/x-icon" }
        if lower.hasSuffix(".woff") { return "font/woff" }
        if lower.hasSuffix(".woff2") { return "font/woff2" }
        if lower.hasSuffix(".ttf") { return "font/ttf" }
        if lower.hasSuffix(".otf") { return "font/otf" }
        if lower.hasSuffix(".eot") { return "application/vnd.ms-fontobject" }
        return "application/octet-stream"
    }

    func webView(_ webView: WKWebView, start urlSchemeTask: WKURLSchemeTask) {
        guard let url = urlSchemeTask.request.url,
              let bucket = url.host,
              !bucket.isEmpty,
              let resRoot = Bundle.main.resourceURL else {
            urlSchemeTask.didFailWithError(NSError(domain: "TalkDSLAsset", code: 404))
            return
        }
        let rawPath = url.path.trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        let relPath = rawPath.isEmpty ? "index.html" : rawPath
        let candidates = [
            resRoot.appendingPathComponent("WebAssets").appendingPathComponent(bucket).appendingPathComponent(relPath),
            resRoot.appendingPathComponent("Assets").appendingPathComponent(bucket).appendingPathComponent(relPath),
            resRoot.appendingPathComponent(bucket).appendingPathComponent(relPath)
        ]
        var fileUrl = candidates.first { FileManager.default.fileExists(atPath: $0.path) }
        if fileUrl == nil && !URL(fileURLWithPath: relPath).lastPathComponent.contains(".") {
            let fallbacks = [
                resRoot.appendingPathComponent("WebAssets").appendingPathComponent(bucket).appendingPathComponent("index.html"),
                resRoot.appendingPathComponent("Assets").appendingPathComponent(bucket).appendingPathComponent("index.html"),
                resRoot.appendingPathComponent(bucket).appendingPathComponent("index.html")
            ]
            fileUrl = fallbacks.first { FileManager.default.fileExists(atPath: $0.path) }
        }
        guard let resolved = fileUrl, let data = try? Data(contentsOf: resolved) else {
            let resp = HTTPURLResponse(url: url, statusCode: 404, httpVersion: "HTTP/1.1", headerFields: ["Content-Type": "text/plain"])!
            urlSchemeTask.didReceive(resp)
            urlSchemeTask.didReceive(Data("Not Found".utf8))
            urlSchemeTask.didFinish()
            return
        }
        let mime = Self.mimeType(for: resolved.path)
        let resp = HTTPURLResponse(
            url: url,
            statusCode: 200,
            httpVersion: "HTTP/1.1",
            headerFields: [
                "Content-Type": mime,
                "Content-Length": "\(data.count)",
                "Access-Control-Allow-Origin": "*",
                "Cache-Control": "no-cache"
            ]
        )!
        urlSchemeTask.didReceive(resp)
        urlSchemeTask.didReceive(data)
        urlSchemeTask.didFinish()
    }

    func webView(_ webView: WKWebView, stop urlSchemeTask: WKURLSchemeTask) {}
}

private struct SsWebView: UIViewRepresentable {
    let source: String

    final class Coordinator {
        var lastSource: String?
    }

    func makeCoordinator() -> Coordinator { Coordinator() }

    func makeUIView(context: Context) -> WKWebView {
        let config = WKWebViewConfiguration()
        config.setURLSchemeHandler(SsAssetSchemeHandler(), forURLScheme: "talkdsl-asset")
        let view = WKWebView(frame: .zero, configuration: config)
        load(source, into: view, coordinator: context.coordinator)
        return view
    }

    func updateUIView(_ uiView: WKWebView, context: Context) {
        load(source, into: uiView, coordinator: context.coordinator)
    }

    private func load(_ source: String, into view: WKWebView, coordinator: Coordinator) {
        let trimmed = source.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty, coordinator.lastSource != trimmed else { return }
        coordinator.lastSource = trimmed
        if trimmed.lowercased().hasPrefix("<") {
            view.loadHTMLString(source, baseURL: nil)
            return
        }
        let resolvedStr: String
        if trimmed.lowercased().hasPrefix("asset://") {
            let rest = String(trimmed.dropFirst("asset://".count)).trimmingCharacters(in: CharacterSet(charactersIn: "/"))
            if let slash = rest.firstIndex(of: "/") {
                let bucket = String(rest[..<slash])
                let rawPath = String(rest[rest.index(after: slash)...])
                let routePath = rawPath.lowercased() == "index.html" ? "" : rawPath
                resolvedStr = "talkdsl-asset://\(bucket)/\(routePath)"
            } else {
                resolvedStr = "talkdsl-asset://\(rest)/"
            }
        } else {
            resolvedStr = trimmed
        }
        guard let url = URL(string: resolvedStr) else { return }
        view.load(URLRequest(url: url))
    }
}
#endif

/// HOST_PARITY: GraphicsViewAnalogClock — ControlGallery GraphicsDrawable (live time).
private struct SsAnalogClock: View {
    var body: some View {
        TimelineView(.periodic(from: .now, by: 0.1)) { context in
            Canvas { ctx, size in
                let now = context.date
                let cx = size.width / 2
                let cy = size.height / 2
                let scale = min(size.width, size.height) / 200
                let mark = Color(red: 140/255, green: 135/255, blue: 159/255)
                let hand = Color(red: 23/255, green: 21/255, blue: 31/255)
                let second = Color(red: 244/255, green: 63/255, blue: 94/255)
                for angle in stride(from: 0, to: 360, by: 6) {
                    let r: CGFloat = angle % 30 == 0 ? 4 : 2
                    var t = CGAffineTransform.identity
                        .translatedBy(x: cx, y: cy)
                        .scaledBy(x: scale, y: scale)
                        .rotated(by: CGFloat(angle) * .pi / 180)
                    let pt = CGPoint(x: 0, y: -90).applying(t)
                    let rect = CGRect(x: pt.x - r * scale, y: pt.y - r * scale, width: r * 2 * scale, height: r * 2 * scale)
                    ctx.fill(Path(ellipseIn: rect), with: .color(mark))
                }
                func handPath(_ degrees: Double, _ y0: CGFloat, _ y1: CGFloat) -> Path {
                    var p = Path()
                    var t = CGAffineTransform.identity
                        .translatedBy(x: cx, y: cy)
                        .scaledBy(x: scale, y: scale)
                        .rotated(by: CGFloat(degrees) * .pi / 180)
                    p.move(to: CGPoint(x: 0, y: y0).applying(t))
                    p.addLine(to: CGPoint(x: 0, y: y1).applying(t))
                    return p
                }
                let cal = Calendar.current
                let h = cal.component(.hour, from: now) % 12
                let m = cal.component(.minute, from: now)
                let s = cal.component(.second, from: now)
                let ms = cal.component(.nanosecond, from: now)
                let hourDeg = 30.0 * Double(h) + Double(m) / 2.0
                let minuteDeg = 6.0 * Double(m) + Double(s) / 10.0
                let secondDeg = 6.0 * Double(s) + Double(ms) * 6e-9
                ctx.stroke(handPath(hourDeg, 0, -50), with: .color(hand), style: StrokeStyle(lineWidth: 20 * scale, lineCap: .round))
                ctx.stroke(handPath(minuteDeg, 0, -70), with: .color(hand), style: StrokeStyle(lineWidth: 10 * scale, lineCap: .round))
                ctx.stroke(handPath(secondDeg, 10, -80), with: .color(second), style: StrokeStyle(lineWidth: 2 * scale, lineCap: .round))
            }
        }
    }
}

/// HOST_PARITY: SwipeViewReveal — swipe left to reveal rightItems:.
private struct SsSwipeView: View {
    let node: TalkDSLWidget
    let render: (TalkDSLWidget) -> AnyView
    @State private var offsetX: CGFloat = 0
    private let actionW: CGFloat = 88

    var body: some View {
        ZStack(alignment: .trailing) {
            if let actions = node.props["rightItems"] as? TalkDSLWidget {
                render(actions)
                    .frame(width: actionW)
            }
            Group {
                ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                    render(child)
                }
            }
            .offset(x: offsetX)
            .gesture(
                DragGesture()
                    .onChanged { value in
                        let dx = value.translation.width
                        offsetX = min(0, max(-actionW, dx))
                    }
                    .onEnded { value in
                        withAnimation(.easeOut(duration: 0.18)) {
                            offsetX = value.translation.width < -actionW * 0.45 ? -actionW : 0
                        }
                    }
            )
        }
        .clipped()
    }
}

/// HOST_PARITY: CarouselIndicatorPosition — carouselPosition:/onCarouselPosition:
private struct SsCarouselPager: View {
    let node: TalkDSLWidget
    let render: (TalkDSLWidget) -> AnyView
    @State private var page: Int = 0
    @State private var applying = false

    private var pages: [TalkDSLWidget] { ssFlattenCarouselPages(node) }
    private var dotCount: Int {
        max(0, Int(ssDouble(node.props["carouselDotCount"] ?? 0)))
    }
    private var swipeKey: String? {
        guard let raw = node.props["animationKey"] else { return nil }
        let k = ssKeyString(raw)
        return k.isEmpty ? nil : k
    }
    private var target: Int {
        let n = pages.count
        guard n > 0 else { return 0 }
        let pos = Int(ssDouble(node.props["carouselPosition"] ?? 0))
        return ssCarouselPageForPosition(pos, dotCount, n)
    }

    var body: some View {
        TabView(selection: $page) {
            ForEach(Array(pages.enumerated()), id: \.offset) { i, child in
                render(child)
                    .tag(i)
            }
        }
        .tabViewStyle(.page(indexDisplayMode: .never))
        .onAppear {
            applying = true
            page = target
            applying = false
            if let key = swipeKey {
                TalkDSLSwipeChrome.register(key: key) { pos in
                    let pageIdx = ssCarouselPageForPosition(pos, dotCount, pages.count)
                    withAnimation(.easeOut(duration: 0.45)) {
                        applying = true
                        page = pageIdx
                        applying = false
                    }
                }
            }
        }
        .onDisappear {
            if let key = swipeKey {
                TalkDSLSwipeChrome.unregister(key: key)
            }
        }
        .onChange(of: target) { newTarget in
            guard page != newTarget else { return }
            applying = true
            page = newTarget
            applying = false
        }
        .onChange(of: page) { newPage in
            guard !applying else { return }
            if let onPos = node.props["onCarouselPosition"] {
                // Report proportional dot index when dots < pages (MAUI MaximumVisible).
                let n = pages.count
                let dots = dotCount > 0 ? dotCount : n
                let report: Int
                if dots <= 1 || n <= 1 {
                    report = 0
                } else if newPage <= 0 {
                    report = 0
                } else if newPage >= n - 1 {
                    report = dots - 1
                } else {
                    report = Int((Double(newPage) * Double(dots - 1) / Double(n - 1)).rounded())
                }
                _ = ssCallBlock(onPos, report)
            }
        }
    }
}

/// Two-way Flyout host: keeps NavigationSplitView visibility aligned with MVU isOpen
/// and only fires onDismiss after the view is armed (avoids same-frame close on open).
private struct SsFlyoutHost: View {
    let isOpen: Bool
    let paneWidth: CGFloat
    let pane: AnyView?
    let detail: AnyView?
    let onDismiss: Any?

    @State private var columnVisibility: NavigationSplitViewVisibility = .detailOnly
    @State private var syncing = false
    @State private var armed = false
    @Environment(\.horizontalSizeClass) private var sizeClass

    var body: some View {
        if sizeClass == .compact {
            // iPhone: the page stays put and the menu covers it. NavigationSplitView
            // on a compact width shows the sidebar as the whole screen.
            ZStack(alignment: .leading) {
                Group {
                    if let detail { detail } else { EmptyView() }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .background(Color(red: 242.0/255.0, green: 242.0/255.0, blue: 242.0/255.0))
                Color.black.opacity(isOpen ? 0.35 : 0)
                    .ignoresSafeArea()
                    .allowsHitTesting(isOpen)
                    .onTapGesture { _ = ssCallBlock(onDismiss) }
                Group {
                    if let pane { pane } else { EmptyView() }
                }
                .frame(width: paneWidth, alignment: .topLeading)
                .frame(maxHeight: .infinity, alignment: .top)
                .background(Color.white)
                .offset(x: isOpen ? 0 : -paneWidth)
                .allowsHitTesting(isOpen)
            }
            .animation(.easeOut(duration: 0.32), value: isOpen)
        } else {
        NavigationSplitView(columnVisibility: $columnVisibility) {
            // MAUI FlyoutPage chrome (light grouped background).
            Group {
                if let pane {
                    pane.navigationSplitViewColumnWidth(min: paneWidth, ideal: paneWidth, max: paneWidth)
                } else {
                    EmptyView()
                }
            }
            .background(Color(red: 242.0/255.0, green: 242.0/255.0, blue: 247.0/255.0))
        } detail: {
            Group {
                if let detail {
                    detail
                } else {
                    EmptyView()
                }
            }
            .background(Color.white)
        }
        .onAppear {
            syncing = true
            columnVisibility = isOpen ? .doubleColumn : .detailOnly
            DispatchQueue.main.async {
                syncing = false
                armed = true
            }
        }
        .onChange(of: isOpen) { open in
            syncing = true
            columnVisibility = open ? .doubleColumn : .detailOnly
            DispatchQueue.main.async { syncing = false }
        }
        .onChange(of: columnVisibility) { visibility in
            guard armed, !syncing, isOpen, visibility == .detailOnly else { return }
            _ = ssCallBlock(onDismiss)
        }
        }
    }
}

private func ssOverlayPositioned(_ child: TalkDSLWidget) -> Bool {
    let h = ssAsString(child.props["alignment"] ?? "").lowercased()
    if h.contains("stretch") || h.contains("fill") { return false }
    let v = ssAsString((child.props["verticalAlignment"] ?? nil) ?? (child.props["vAlign"] ?? "")).lowercased()
    let horizontal = h.contains("center") || h.contains("middle") || h.contains("start")
        || h.contains("left") || h.contains("end") || h.contains("right")
        || h.contains("lead") || h.contains("trail")
    let vertical = v.contains("center") || v.contains("middle") || v.contains("top")
        || v.contains("bottom") || v.contains("start") || v.contains("end")
    return horizontal || vertical
}

private struct SsAbsoluteBounds {
    let x: Double
    let y: Double
    let w: Double
    let h: Double
    let xProp: Bool
    let yProp: Bool
    let wProp: Bool
    let hProp: Bool
}

private func ssParseAbsoluteBounds(_ node: TalkDSLWidget) -> SsAbsoluteBounds {
    let flagsRaw = ssAsString((node.props["layoutFlags"] ?? nil) ?? (node.props["LayoutFlags"] ?? "")).trimmingCharacters(in: CharacterSet(charactersIn: "# ")).lowercased()
    var xProp = flagsRaw.contains("all") || flagsRaw.contains("positionproportional") || flagsRaw.contains("xproportional")
    var yProp = flagsRaw.contains("all") || flagsRaw.contains("positionproportional") || flagsRaw.contains("yproportional")
    let wProp = flagsRaw.contains("all") || flagsRaw.contains("sizeproportional") || flagsRaw.contains("widthproportional")
    let hProp = flagsRaw.contains("all") || flagsRaw.contains("sizeproportional") || flagsRaw.contains("heightproportional")
    let boundsRaw = ssAsString((node.props["layoutBounds"] ?? nil) ?? (node.props["LayoutBounds"] ?? ""))
    let parts = boundsRaw.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }
    func coord(_ s: String) -> Double? {
        if s.isEmpty || s.caseInsensitiveCompare("AutoSize") == .orderedSame || s == "-1" { return nil }
        return Double(s)
    }
    var x = 0.0, y = 0.0, w = -1.0, h = -1.0
    if parts.count >= 2, let px = coord(parts[0]), let py = coord(parts[1]) {
        x = px; y = py
        if parts.count >= 4 {
            if let pw = coord(parts[2]) { w = pw }
            if let ph = coord(parts[3]) { h = ph }
        }
        if flagsRaw.isEmpty && x >= 0 && x <= 1 && y >= 0 && y <= 1 {
            xProp = true; yProp = true
        }
    }
    return SsAbsoluteBounds(x: x, y: y, w: w, h: h, xProp: xProp, yProp: yProp, wProp: wProp, hProp: hProp)
}

private func ssOverlayAlignment(_ node: TalkDSLWidget) -> Alignment {
    let h = ssAsString(node.props["alignment"] ?? "").lowercased()
    let v = ssAsString((node.props["verticalAlignment"] ?? nil) ?? (node.props["vAlign"] ?? "")).lowercased()
    let horizontal: HorizontalAlignment =
        (h.contains("end") || h.contains("right") || h.contains("trail")) ? .trailing
        : (h.contains("start") || h.contains("left") || h.contains("lead")) ? .leading
        : .center
    let vertical: VerticalAlignment =
        (v.contains("bottom") || v.contains("end")) ? .bottom
        : (v.contains("top") || v.contains("start")) ? .top
        : .center
    return Alignment(horizontal: horizontal, vertical: vertical)
}

private var ssThemeIsDark = false

private func ssResolveThemeColor(_ raw: String) -> String {
    func grab(_ name: String) -> String? {
        guard let range = raw.range(of: name + "=", options: .caseInsensitive) else { return nil }
        var rest = raw[range.upperBound...]
        while rest.first == " " { rest = rest.dropFirst() }
        let end = rest.firstIndex(where: { $0 == "," || $0 == "}" }) ?? rest.endIndex
        let value = rest[..<end].trimmingCharacters(in: .whitespaces)
        return value.isEmpty ? nil : value
    }
    if ssThemeIsDark {
        return grab("Dark") ?? grab("Default") ?? grab("Light") ?? raw
    }
    return grab("Light") ?? grab("Default") ?? grab("Dark") ?? raw
}

private func ssEdgeInsets(_ value: Any?) -> EdgeInsets? {
    guard let value else { return nil }
    let parts = ssAsString(value).split(separator: ",").compactMap {
        Double($0.trimmingCharacters(in: .whitespaces))
    }
    switch parts.count {
    case 1:
        return EdgeInsets(top: parts[0], leading: parts[0], bottom: parts[0], trailing: parts[0])
    case 2:
        return EdgeInsets(top: parts[1], leading: parts[0], bottom: parts[1], trailing: parts[0])
    case 4:
        return EdgeInsets(top: parts[1], leading: parts[0], bottom: parts[3], trailing: parts[2])
    default:
        return nil
    }
}

private func ssIosFontName(_ family: String) -> String {
    let key = family.lowercased().replacingOccurrences(of: " ", with: "")
    if key.contains("fluent") { return "FluentSystemIcons-Regular" }
    if key.contains("opensans") && key.contains("semibold") { return "OpenSans-Semibold" }
    if key.contains("opensans") { return "OpenSans-Regular" }
    if key.contains("segoe") { return "SegoeUI-Semibold" }
    return family
}

private struct SsDoughnutSlice {
    let title: String
    let value: Double
    let color: Color
}

private func ssDoughnutSlices(_ raw: Any?) -> [SsDoughnutSlice] {
    let list = (raw as? [Any?]) ?? ssCoerceList(raw)
    var slices: [SsDoughnutSlice] = []
    for item in list {
        let title = ssAsString(ssDictGet(item, "title")).trimmingCharacters(in: .whitespaces)
        let value = ssDouble(ssDictGet(item, "value") ?? ssDictGet(item, "count"))
        if title.isEmpty || value <= 0 { continue }
        let color = ssColor(ssDictGet(item, "color")) ?? Color(red: 81.0/255.0, green: 43.0/255.0, blue: 212.0/255.0)
        slices.append(SsDoughnutSlice(title: title, value: value, color: color))
    }
    return slices
}

private func ssDictGet(_ item: Any?, _ key: String) -> Any? {
    if let map = item as? [String: Any?] {
        return map[key] ?? nil
    }
    if let map = item as? [String: Any] {
        return map[key]
    }
    if let map = item as? NSDictionary {
        return map[key]
    }
    return nil
}

private struct SsDatePickerView: View {
    // HOST_PARITY: DatePickerNativeDialog
    let node: TalkDSLWidget
    @State private var fallbackDate: Date = Date()

    private static func parseDate(_ raw: String) -> Date? {
        let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        for pattern in ["yyyy-MM-dd", "M/d/yyyy", "MM/dd/yyyy"] {
            let f = DateFormatter()
            f.locale = Locale(identifier: "en_US_POSIX")
            f.dateFormat = pattern
            if let d = f.date(from: trimmed) { return d }
        }
        return nil
    }

    private static func toIso(_ date: Date) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = "yyyy-MM-dd"
        return f.string(from: date)
    }

    var body: some View {
        let raw = ssAsString((node.props["value"] ?? nil) ?? (node.props["date"] ?? ""))
        let onChange = node.props["onChange"] ?? nil
        let binding = Binding<Date>(
            get: { Self.parseDate(raw) ?? fallbackDate },
            set: { next in
                fallbackDate = next
                if onChange != nil {
                    _ = ssCallBlock(onChange, Self.toIso(next))
                }
            }
        )
        return SwiftUI.DatePicker("", selection: binding, displayedComponents: [.date])
            .labelsHidden()
    }
}

private struct SsTimePickerView: View {
    // HOST_PARITY: TimePickerNativeDialog
    let node: TalkDSLWidget
    @State private var fallbackTime: Date = Calendar.current.date(bySettingHour: 9, minute: 0, second: 0, of: Date()) ?? Date()

    private static func parseTime(_ raw: String) -> Date? {
        let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        for pattern in ["h:mm:ss a", "h:mm a", "HH:mm:ss", "HH:mm"] {
            let f = DateFormatter()
            f.locale = Locale(identifier: "en_US_POSIX")
            f.dateFormat = pattern
            if let d = f.date(from: trimmed) { return d }
        }
        return nil
    }

    private static func formatTime(_ date: Date, format: String) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.dateFormat = format == "T" ? "h:mm:ss a" : "h:mm a"
        return f.string(from: date)
    }

    var body: some View {
        let raw = ssAsString((node.props["value"] ?? nil) ?? (node.props["time"] ?? ""))
        let fmt = ssAsString(node.props["format"] ?? "")
        let onChange = node.props["onChange"] ?? nil
        let binding = Binding<Date>(
            get: { Self.parseTime(raw) ?? fallbackTime },
            set: { next in
                fallbackTime = next
                if onChange != nil {
                    _ = ssCallBlock(onChange, Self.formatTime(next, format: fmt))
                }
            }
        )
        return SwiftUI.DatePicker("", selection: binding, displayedComponents: [.hourAndMinute])
            .labelsHidden()
    }
}

private struct SsPickerView: View {
    // HOST_PARITY: PickerControl
    let node: TalkDSLWidget
    @State private var fallbackSelected: String = ""

    var body: some View {
        let items = (((node.props["items"] ?? nil) as? [Any?]) ?? []).map { ssAsString($0) }.filter { !$0.isEmpty }
        let selected = ssAsString(node.props["selectedItem"] ?? "")
        let title = ssAsString((node.props["title"] ?? nil) ?? (node.props["placeholder"] ?? ""))
        let onSelect = (node.props["onSelect"] ?? nil) ?? (node.props["onChange"] ?? nil)
        let current = (!selected.isEmpty && onSelect != nil) ? selected : fallbackSelected
        let labelText = !current.isEmpty ? current : (!title.isEmpty ? title : "Select…")
        return SwiftUI.Menu {
            ForEach(items, id: \.self) { item in
                SwiftUI.Button(item) {
                    fallbackSelected = item
                    if onSelect != nil { _ = ssCallBlock(onSelect, item) }
                }
            }
        } label: {
            HStack {
                Text(labelText)
                    .foregroundColor(current.isEmpty ? Color.gray : Color.primary)
                Spacer()
                Text("▾").foregroundColor(Color.secondary)
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 10)
            .background(RoundedRectangle(cornerRadius: 10).stroke(Color.gray.opacity(0.4), lineWidth: 1))
        }
    }
}

private struct SsGridView: View {
    // HOST_PARITY: Grid2DTracksAndSpans
    let node: TalkDSLWidget
    let render: (TalkDSLWidget) -> AnyView

    private enum Track { case auto, fixed(CGFloat), star(CGFloat) }

    private static func parseTracks(_ spec: String, count: Int) -> [Track] {
        let parts = spec.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
        return (0..<max(1, count)).map { i in
            let token = i < parts.count ? parts[i] : "*"
            if token.lowercased() == "auto" { return .auto }
            if token == "*" { return .star(1) }
            if token.hasSuffix("*"), let w = Double(token.dropLast()), w > 0 { return .star(CGFloat(w)) }
            if let f = Double(token) { return .fixed(CGFloat(max(0, f))) }
            return .star(1)
        }
    }

    var body: some View {
        let spacing = CGFloat(ssDouble(node.props["spacing"] ?? 0))
        let colSpec = ssAsString(node.props["columnWidths"] ?? "")
        let rowSpec = ssAsString(node.props["rowHeights"] ?? "")
        let visible = node.children.filter { child in
            guard let v = child.props["visible"] ?? nil else { return true }
            return ssBool(v)
        }
        let declCols = colSpec.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.count
        let declRows = rowSpec.split(separator: ",").map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }.count
        var colCount = max(1, Int(ssDouble(node.props["columns"] ?? 1)), declCols)
        var rowCount = max(1, Int(ssDouble(node.props["rows"] ?? 1)), declRows)
        for child in visible {
            let r = max(0, Int(ssDouble(child.props["row"] ?? 0)))
            let c = max(0, Int(ssDouble(child.props["column"] ?? 0)))
            let rs = max(1, Int(ssDouble(child.props["rowSpan"] ?? 1)))
            let cs = max(1, Int(ssDouble(child.props["columnSpan"] ?? 1)))
            if r + rs > rowCount { rowCount = r + rs }
            if c + cs > colCount { colCount = c + cs }
        }
        let colTracks = Self.parseTracks(colSpec, count: colCount)
        let rowTracks = Self.parseTracks(rowSpec, count: rowCount)
        return GeometryReader { geo in
            let colGaps = spacing * CGFloat(max(0, colCount - 1))
            let rowGaps = spacing * CGFloat(max(0, rowCount - 1))
            let colWidths = Self.resolve(tracks: colTracks, total: max(0, geo.size.width - colGaps), autoFallback: 110)
            let rowHeights = Self.resolve(tracks: rowTracks, total: max(0, geo.size.height - rowGaps), autoFallback: 40)
            let colOffsets = Self.offsets(sizes: colWidths, gap: spacing)
            let rowOffsets = Self.offsets(sizes: rowHeights, gap: spacing)
            ZStack(alignment: .topLeading) {
                ForEach(Array(visible.enumerated()), id: \.offset) { idx, child in
                    let r = min(max(0, Int(ssDouble(child.props["row"] ?? 0))), rowCount - 1)
                    let cRaw = child.props["column"] != nil ? Int(ssDouble(child.props["column"] ?? 0)) : (rowCount == 1 ? idx : 0)
                    let c = min(max(0, cRaw), colCount - 1)
                    let rs = min(max(1, Int(ssDouble(child.props["rowSpan"] ?? 1))), rowCount - r)
                    let cs = min(max(1, Int(ssDouble(child.props["columnSpan"] ?? 1))), colCount - c)
                    let cw = colWidths[c..<(c + cs)].reduce(0, +) + spacing * CGFloat(max(0, cs - 1))
                    let ch = rowHeights[r..<(r + rs)].reduce(0, +) + spacing * CGFloat(max(0, rs - 1))
                    render(child)
                        .frame(width: max(0, cw), height: max(0, ch))
                        .offset(x: colOffsets[c], y: rowOffsets[r])
                }
            }
            .frame(width: geo.size.width, height: geo.size.height, alignment: .topLeading)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private static func resolve(tracks: [Track], total: CGFloat, autoFallback: CGFloat) -> [CGFloat] {
        var out = Array(repeating: CGFloat(0), count: tracks.count)
        var used: CGFloat = 0
        var starSum: CGFloat = 0
        for (i, t) in tracks.enumerated() {
            switch t {
            case .fixed(let f): out[i] = f; used += f
            case .auto: out[i] = autoFallback; used += autoFallback
            case .star(let w): starSum += w
            }
        }
        let avail = max(0, total - used)
        if starSum > 0 {
            for (i, t) in tracks.enumerated() {
                if case .star(let w) = t { out[i] = avail * (w / starSum) }
            }
        }
        return out
    }

    private static func offsets(sizes: [CGFloat], gap: CGFloat) -> [CGFloat] {
        var res = Array(repeating: CGFloat(0), count: sizes.count)
        for i in 1..<sizes.count { res[i] = res[i - 1] + sizes[i - 1] + gap }
        return res
    }
}

private struct SsStepperView: View {
    // HOST_PARITY: StepperControl
    let node: TalkDSLWidget
    @State private var fallbackVal: Double = 0

    var body: some View {
        let rawMin = ssDouble(node.props["min"] ?? 0)
        let rawMax = ssDouble(node.props["max"] ?? 100)
        let lo = min(rawMin, rawMax)
        let hi = max(rawMin, rawMax)
        let rawStep = ssDouble(node.props["increment"] ?? 1)
        let step = rawStep > 0 ? rawStep : 1
        let hasPropVal = node.props["value"] != nil
        let propVal = min(max(ssDouble(node.props["value"] ?? lo), lo), hi)
        let onChange = node.props["onChange"] ?? nil
        let binding = Binding<Double>(
            get: { (onChange != nil && hasPropVal) ? propVal : min(max(fallbackVal, lo), hi) },
            set: { next in
                let clamped = (min(max(next, lo), hi) * 10000.0).rounded() / 10000.0
                fallbackVal = clamped
                if onChange != nil { _ = ssCallBlock(onChange, clamped) }
            }
        )
        return SwiftUI.Stepper("", value: binding, in: lo...hi, step: step)
            .labelsHidden()
    }
}

private struct SsDoughnutChart: View {
    let node: TalkDSLWidget
    var body: some View {
        let height = CGFloat(ssDouble(node.props["height"] ?? 200))
        let slices = ssDoughnutSlices(node.props["slices"] ?? nil)
        Canvas { context, size in
            let total = slices.reduce(0.0) { $0 + $1.value }
            guard total > 0 else { return }
            let outer = min(size.width, size.height) * 0.30
            let thickness = outer * 0.32
            let radius = outer - thickness / 2
            let center = CGPoint(x: size.width / 2, y: size.height / 2)
            var start = 0.0
            let label = ssThemeIsDark
                ? Color(red: 195.0/255.0, green: 195.0/255.0, blue: 195.0/255.0)
                : Color(red: 13.0/255.0, green: 13.0/255.0, blue: 13.0/255.0)
            for slice in slices {
                let sweep = slice.value / total * 360.0
                var arc = Path()
                arc.addArc(
                    center: center,
                    radius: radius,
                    startAngle: .degrees(start),
                    endAngle: .degrees(start + sweep),
                    clockwise: true
                )
                context.stroke(arc, with: .color(slice.color), style: StrokeStyle(lineWidth: thickness, lineCap: .butt))
                let mid = (start + sweep / 2) * Double.pi / 180
                let edge = CGPoint(
                    x: center.x + (radius + thickness / 2) * cos(mid),
                    y: center.y + (radius + thickness / 2) * sin(mid)
                )
                let right = cos(mid) >= 0
                let end = CGPoint(x: edge.x + (right ? 28 : -28), y: edge.y)
                var line = Path()
                line.move(to: edge)
                line.addLine(to: end)
                context.stroke(line, with: .color(slice.color), lineWidth: 3)
                let count = abs(slice.value - slice.value.rounded()) < 0.001
                    ? String(Int(slice.value.rounded()))
                    : String(slice.value)
                let resolved = context.resolve(
                    Text("\(slice.title): \(count)").font(.system(size: 14)).foregroundColor(label)
                )
                let textWidth = resolved.measure(in: size).width
                let origin = CGPoint(x: right ? end.x + 8 : end.x - 8 - textWidth, y: end.y - 8)
                context.draw(resolved, at: origin, anchor: .topLeading)
                start += sweep
            }
        }
        .frame(maxWidth: .infinity)
        .frame(height: height)
    }
}

public func ssColor(_ value: Any?) -> Color? {
    guard let v = value else { return nil }
    var raw = ((v as? TalkDSLSymbol)?.name ?? ssAsString(v)).trimmingCharacters(in: .whitespacesAndNewlines)
    if raw.lowercased().contains("appthemebinding") {
        raw = ssResolveThemeColor(raw)
    }
    switch raw.lowercased() {
    case "blue": return .blue
    case "red": return .red
    case "green": return .green
    case "yellow": return .yellow
    case "orange": return .orange
    case "purple": return .purple
    case "pink": return .pink
    case "gray", "grey": return .gray
    case "white": return .white
    case "black": return .black
    case "clear", "transparent": return .clear
    case "cyan": return .cyan
    case "teal": return .teal
    case "indigo": return .indigo
    case "mint": return .mint
    case "brown": return .brown
    default:
        let hex = raw.hasPrefix("#") ? String(raw.dropFirst()) : raw
        if hex.count == 8, let n = UInt64(hex, radix: 16) {
            let a = Double((n >> 24) & 0xFF) / 255.0
            let r = Double((n >> 16) & 0xFF) / 255.0
            let g = Double((n >> 8) & 0xFF) / 255.0
            let b = Double(n & 0xFF) / 255.0
            return Color(.sRGB, red: r, green: g, blue: b, opacity: a)
        }
        if hex.count == 6, let n = UInt64(hex, radix: 16) {
            let r = Double((n >> 16) & 0xFF) / 255.0
            let g = Double((n >> 8) & 0xFF) / 255.0
            let b = Double(n & 0xFF) / 255.0
            return Color(red: r, green: g, blue: b)
        }
        return nil
    }
}

/// TextField borders: borderColor = idle, focusBorderColor = focused.
/// multiline: true → TextEditor (MAUI Editor); typing starts at the top of a tall field.
/// searchBar: magnifier + Clear (×) when text is present (HOST_PARITY: SearchBarClearButton).
/// HOST_PARITY: SearchBarTextFieldInPlacePatch — @Binding keeps the field across onChange rebuilds.
private struct FocusBorderTextField: View {
    let placeholder: String
    @Binding var text: String
    let idleBorder: Color?
    let focusBorder: Color?
    let onSubmit: () -> Void
    var multiline: Bool = false
    var searchBar: Bool = false
    @FocusState private var focused: Bool

    private var activeBorder: Color? {
        focused ? (focusBorder ?? idleBorder) : idleBorder
    }

    private var lineWidth: CGFloat {
        guard activeBorder != nil else { return 0 }
        return (focused && focusBorder != nil) ? 3 : 2
    }

    var body: some View {
        Group {
            if multiline {
                ZStack(alignment: .topLeading) {
                    if text.isEmpty {
                        Text(placeholder)
                            .foregroundColor(Color(white: 0.55))
                            .padding(.horizontal, 4)
                            .padding(.vertical, 8)
                    }
                    TextEditor(text: $text)
                        .scrollContentBackground(.hidden)
                        .frame(minHeight: 120, maxHeight: .infinity, alignment: .topLeading)
                }
            } else if searchBar {
                HStack(spacing: 6) {
                    Text("⌕")
                        .foregroundColor(Color(white: 0.55))
                    SwiftUI.TextField(placeholder, text: $text)
                        .textFieldStyle(.plain)
                        .onSubmit(onSubmit)
                    if !text.isEmpty {
                        Button(action: { text = "" }) {
                            Text("✕")
                                .foregroundColor(Color(white: 0.55))
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 8)
                .padding(.vertical, 8)
                .background(Color(white: 0.96))
                .cornerRadius(10)
            } else {
                SwiftUI.TextField(placeholder, text: $text)
                    .textFieldStyle(.roundedBorder)
                    .onSubmit(onSubmit)
            }
        }
        .focused($focused)
        .overlay(
            RoundedRectangle(cornerRadius: searchBar ? 10 : 6)
                .stroke(activeBorder ?? Color.clear, lineWidth: lineWidth)
        )
    }
}

public struct TalkDSLWidgetView: View {
    public let node: TalkDSLWidget
    public init(_ node: TalkDSLWidget) { self.node = node }
    public var body: some View { renderNode(node) }

    private func renderNode(_ node: TalkDSLWidget) -> AnyView {
        if let stored = node.props["visible"], let value = stored, !ssBool(value) {
            return AnyView(EmptyView())
        }
        if let stored = node.props["userAppTheme"], let theme = stored {
            ssThemeIsDark = ssAsString(theme).lowercased().contains("dark")
        }
        let base: AnyView
        switch node.kind {
        case "VerticalStack", "Card":
            let spacing = CGFloat(ssDouble(node.props["spacing"] ?? 8))
            // equalChildren + rowWeight: the shell title stays content height (weight 0)
            // and the page scroll takes the rest. A plain VStack lets a ScrollView
            // squeeze that title to nothing and draw the heading through it.
            let equal = ssBool(node.props["equalChildren"] ?? nil)
            base = AnyView(VStack(alignment: .leading, spacing: spacing) {
                ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                    let specified = child.props["rowWeight"] ?? nil
                    let weight = equal ? (specified == nil ? 1.0 : ssDouble(specified)) : 0.0
                    let childAlignRaw = ssAsString(child.props["alignment"] ?? "").lowercased()
                    if weight > 0 {
                        renderNode(child)
                            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                    } else if childAlignRaw.contains("center") {
                        renderNode(child)
                            .frame(maxWidth: .infinity, alignment: .center)
                    } else if childAlignRaw.contains("right") || childAlignRaw.contains("end") || childAlignRaw.contains("trailing") {
                        renderNode(child)
                            .frame(maxWidth: .infinity, alignment: .trailing)
                    } else {
                        renderNode(child)
                    }
                }
            }
            .frame(maxWidth: .infinity, maxHeight: equal ? .infinity : nil, alignment: .topLeading))
        case "HorizontalStack", "ResponsiveStack":
            let spacing = CGFloat(ssDouble(node.props["spacing"] ?? 8))
            base = AnyView(HStack(alignment: .center, spacing: spacing) {
                ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                    let fixedW = child.props["width"] != nil || child.kind == "Image" || child.kind == "ImageButton" || child.kind == "Button"
                    if fixedW {
                        renderNode(child)
                    } else {
                        renderNode(child).frame(maxWidth: .infinity, alignment: .leading)
                    }
                }
            })
        case "AbsoluteLayout":
            // HOST_PARITY: AbsoluteLayout Canvas PositionProportional
            let minH = CGFloat(ssDouble(node.props["minHeight"] ?? 220))
            base = AnyView(
                GeometryReader { geo in
                    let hostW = geo.size.width
                    let hostH = max(geo.size.height, minH)
                    ZStack(alignment: .topLeading) {
                        ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                            let b = ssParseAbsoluteBounds(child)
                            let childW: CGFloat? = b.w >= 0 ? CGFloat(b.wProp ? b.w * Double(hostW) : b.w) : nil
                            let childH: CGFloat? = b.h >= 0 ? CGFloat(b.hProp ? b.h * Double(hostH) : b.h) : nil
                            let fx = b.xProp ? CGFloat(b.x) : 0
                            let fy = b.yProp ? CGFloat(b.y) : 0
                            renderNode(child)
                                .frame(width: childW, height: childH, alignment: .topLeading)
                                .frame(
                                    maxWidth: .infinity,
                                    maxHeight: .infinity,
                                    alignment: Alignment(
                                        horizontal: fx <= 0.01 ? .leading : (fx >= 0.99 ? .trailing : .center),
                                        vertical: fy <= 0.01 ? .top : (fy >= 0.99 ? .bottom : .center)
                                    )
                                )
                                .offset(
                                    x: b.xProp ? (fx > 0.01 && fx < 0.99 ? (fx - 0.5) * hostW : 0) : CGFloat(b.x),
                                    y: b.yProp ? (fy > 0.01 && fy < 0.99 ? (fy - 0.5) * hostH : 0) : CGFloat(b.y)
                                )
                        }
                    }
                    .frame(width: hostW, height: hostH, alignment: .topLeading)
                    .clipped()
                }
                .frame(maxWidth: .infinity, minHeight: minH, maxHeight: .infinity)
            )
        case "ProgressBar":
            // HOST_PARITY: ProgressBarControl
            let pbMin = ssDouble(node.props["min"] ?? node.props["minimum"] ?? 0)
            let pbMaxRaw = ssDouble(node.props["max"] ?? node.props["maximum"] ?? 1)
            let pbMax = pbMaxRaw > pbMin ? pbMaxRaw : pbMin + 1
            let pbVal = min(max(ssDouble(node.props["progress"] ?? node.props["value"] ?? pbMin), pbMin), pbMax)
            let pbAccent = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 81.0/255.0, green: 43.0/255.0, blue: 212.0/255.0)
            base = AnyView(
                SwiftUI.ProgressView(value: pbVal - pbMin, total: pbMax - pbMin)
                    .tint(pbAccent)
            )
        case "WrapStack":
            // HOST_PARITY: WrapStackLayout
            let wrapGap = CGFloat(ssDouble(node.props["spacing"] ?? 8))
            base = AnyView(
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 100), spacing: wrapGap)], spacing: wrapGap) {
                    ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                        renderNode(child)
                    }
                }
            )
        case "Grid":
            // HOST_PARITY: Grid2DTracksAndSpans
            base = AnyView(SsGridView(node: node, render: renderNode))
        case "Overlay":
            // A child with alignment is a layer (hamburger, title, + button).
            // The unaligned child is the page and sizes the stack. Giving every
            // child maxHeight and centering it clips the title into the heading.
            let layers = node.children.filter(ssOverlayPositioned)
            let bases = node.children.filter { !ssOverlayPositioned($0) }
            let fillHeight = layers.contains { child in
                let v = ssAsString((child.props["verticalAlignment"] ?? nil) ?? (child.props["vAlign"] ?? "")).lowercased()
                return v.contains("bottom") || v.contains("end")
            }
            if bases.isEmpty {
                base = AnyView(
                    ZStack {
                        ForEach(Array(layers.enumerated()), id: \.offset) { _, child in
                            renderNode(child)
                                .frame(maxWidth: .infinity, alignment: ssOverlayAlignment(child))
                        }
                    }
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: .infinity, alignment: .center)
                )
            } else {
                base = AnyView(
                    ZStack(alignment: .topLeading) {
                        ForEach(Array(bases.enumerated()), id: \.offset) { _, child in
                            renderNode(child)
                                .frame(
                                    maxWidth: .infinity,
                                    maxHeight: fillHeight ? .infinity : nil,
                                    alignment: .topLeading
                                )
                        }
                        ForEach(Array(layers.enumerated()), id: \.offset) { _, child in
                            renderNode(child)
                                .frame(
                                    maxWidth: .infinity,
                                    maxHeight: fillHeight ? .infinity : nil,
                                    alignment: ssOverlayAlignment(child)
                                )
                        }
                    }
                    .frame(maxWidth: .infinity, maxHeight: fillHeight ? .infinity : nil, alignment: .topLeading)
                )
            }
        case "Hamburger":
            let bar = ssColor((node.props["color"] ?? nil) ?? (node.props["foregroundColor"] ?? nil))
                ?? Color(red: 13.0/255.0, green: 13.0/255.0, blue: 13.0/255.0)
            let hamburgerTap = node.props["onTap"] ?? nil
            base = AnyView(
                VStack(spacing: 5) {
                    ForEach(0..<3, id: \.self) { _ in
                        RoundedRectangle(cornerRadius: 1)
                            .fill(bar)
                            .frame(width: 18, height: 2)
                    }
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 10)
                .contentShape(Rectangle())
                .onTapGesture { _ = ssCallBlock(hamburgerTap) }
            )
        case "RefreshView":
            // HOST_PARITY: RefreshViewPointerPull — gesture pull only (not fling-as-refresh).
            let onRefresh = node.props["onRefresh"] ?? nil
            base = AnyView(
                Group {
                    ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                        renderNode(child)
                    }
                }
                .refreshable {
                    _ = ssCallBlock(onRefresh)
                }
            )
        case "SwipeView":
            // HOST_PARITY: SwipeViewReveal — swipe left to reveal rightItems: (not always-visible Delete).
            base = AnyView(SsSwipeView(node: node, render: renderNode))
        case "Ellipse":
            // HOST_PARITY: EllipseShape — MAUI Ellipse fill:/stroke: (true oval).
            let ew = CGFloat(ssDouble(node.props["width"] ?? 100))
            let eh = CGFloat(ssDouble(node.props["height"] ?? 100))
            let eFill = ssColor(node.props["fill"] ?? node.props["backgroundColor"] ?? nil)
            let eStroke = ssColor(node.props["stroke"] ?? node.props["borderColor"] ?? nil)
            let eThick = CGFloat(ssDouble(node.props["strokeThickness"] ?? node.props["borderThickness"] ?? 0))
            base = AnyView(
                Ellipse()
                    .fill(eFill ?? Color.clear)
                    .overlay(
                        Ellipse()
                            .stroke(eStroke ?? Color.clear, lineWidth: (eStroke != nil && eThick <= 0) ? 4 : eThick)
                    )
                    .frame(width: ew, height: eh)
            )
        case "Line":
            // HOST_PARITY: LineShape — MAUI Shapes Line (x1/y1/x2/y2 + stroke).
            let lx1 = CGFloat(ssDouble(node.props["x1"] ?? 0))
            let ly1 = CGFloat(ssDouble(node.props["y1"] ?? 0))
            let lx2 = CGFloat(ssDouble(node.props["x2"] ?? 0))
            let ly2 = CGFloat(ssDouble(node.props["y2"] ?? 0))
            let lStroke = ssColor(node.props["stroke"] ?? node.props["strokeColor"] ?? "#F43F5E") ?? Color(red: 0.957, green: 0.247, blue: 0.369)
            var lThick = CGFloat(ssDouble(node.props["strokeThickness"] ?? 4))
            if lThick <= 0 { lThick = 4 }
            let minX = min(lx1, lx2)
            let minY = min(ly1, ly2)
            let maxX = max(lx1, lx2)
            let maxY = max(ly1, ly2)
            let pad = lThick
            let lw = max(lThick * 2, maxX - minX + pad * 2)
            let lh = max(lThick * 2, maxY - minY + pad * 2)
            base = AnyView(
                Path { path in
                    path.move(to: CGPoint(x: lx1 - minX + pad, y: ly1 - minY + pad))
                    path.addLine(to: CGPoint(x: lx2 - minX + pad, y: ly2 - minY + pad))
                }
                .stroke(lStroke, style: StrokeStyle(lineWidth: lThick, lineCap: .round))
                .frame(width: lw, height: lh)
            )
        case "Polygon":
            // HOST_PARITY: PolygonShape — MAUI Shapes Polygon (points + fill/stroke).
            let ptsRaw = ssAsString(node.props["points"] ?? "")
            let tokens = ptsRaw.replacingOccurrences(of: ",", with: " ")
                .split(whereSeparator: { $0.isWhitespace })
                .compactMap { Double($0) }
            var coords: [(Double, Double)] = []
            var ti = 0
            while ti + 1 < tokens.count {
                coords.append((tokens[ti], tokens[ti + 1]))
                ti += 2
            }
            let pFill = ssColor(node.props["fill"] ?? node.props["backgroundColor"] ?? "#7C5CFF") ?? Color(red: 0.486, green: 0.361, blue: 1.0)
            let pStroke = ssColor(node.props["stroke"] ?? node.props["borderColor"] ?? "")
            var pThick = CGFloat(ssDouble(node.props["strokeThickness"] ?? 0))
            if pStroke != nil && pThick <= 0 { pThick = 3 }
            if coords.count < 3 {
                base = AnyView(Rectangle().fill(pFill).frame(width: 48, height: 48))
            } else {
                let minX = coords.map { $0.0 }.min()!
                let minY = coords.map { $0.1 }.min()!
                let maxX = coords.map { $0.0 }.max()!
                let maxY = coords.map { $0.1 }.max()!
                let pad = max(pThick, 1)
                let pw = max(pad * 2, maxX - minX + pad * 2)
                let ph = max(pad * 2, maxY - minY + pad * 2)
                base = AnyView(
                    Path { path in
                        path.move(to: CGPoint(x: coords[0].0 - minX + pad, y: coords[0].1 - minY + pad))
                        for c in coords.dropFirst() {
                            path.addLine(to: CGPoint(x: c.0 - minX + pad, y: c.1 - minY + pad))
                        }
                        path.closeSubpath()
                    }
                    .fill(pFill, style: FillStyle(eoFill: false, antialiased: true))
                    .overlay(
                        Path { path in
                            path.move(to: CGPoint(x: coords[0].0 - minX + pad, y: coords[0].1 - minY + pad))
                            for c in coords.dropFirst() {
                                path.addLine(to: CGPoint(x: c.0 - minX + pad, y: c.1 - minY + pad))
                            }
                            path.closeSubpath()
                        }
                        .stroke(pStroke ?? Color.clear, lineWidth: pThick)
                    )
                    .frame(width: pw, height: ph)
                )
            }
        case "Polyline":
            // HOST_PARITY: PolylineShape — MAUI Shapes Polyline (points + stroke, Aspect).
            let plRaw = ssAsString(node.props["points"] ?? "")
            let plTokens = plRaw.replacingOccurrences(of: ",", with: " ")
                .split(whereSeparator: { $0.isWhitespace })
                .compactMap { Double($0) }
            var plCoords: [(Double, Double)] = []
            var pli = 0
            while pli + 1 < plTokens.count {
                plCoords.append((plTokens[pli], plTokens[pli + 1]))
                pli += 2
            }
            let plStroke = ssColor(node.props["stroke"] ?? node.props["borderColor"] ?? "#F43F5E") ?? Color(red: 0.957, green: 0.247, blue: 0.369)
            var plThick = CGFloat(ssDouble(node.props["strokeThickness"] ?? 3))
            if plThick <= 0 { plThick = 3 }
            let plJoin: CGLineJoin = {
                switch ssAsString(node.props["strokeLineJoin"] ?? "round").trimmingCharacters(in: CharacterSet(charactersIn: "#")).lowercased() {
                case "bevel": return .bevel
                case "miter": return .miter
                default: return .round
                }
            }()
            let plW = CGFloat(ssDouble(node.props["width"] ?? 260))
            let plH = CGFloat(ssDouble(node.props["height"] ?? 160))
            let plAspect = ssAsString(node.props["aspect"] ?? "uniform").trimmingCharacters(in: CharacterSet(charactersIn: "#")).lowercased()
            if plCoords.count < 2 {
                base = AnyView(Color.clear.frame(width: plW, height: plH))
            } else {
                let minX = plCoords.map { $0.0 }.min()!
                let minY = plCoords.map { $0.1 }.min()!
                let maxX = plCoords.map { $0.0 }.max()!
                let maxY = plCoords.map { $0.1 }.max()!
                let spanX = max(maxX - minX, 0.001)
                let spanY = max(maxY - minY, 0.001)
                base = AnyView(
                    Path { path in
                        let pad = plThick
                        let availW = max(plW - pad * 2, 1)
                        let availH = max(plH - pad * 2, 1)
                        let sx = availW / spanX
                        let sy = availH / spanY
                        let scale: CGFloat = {
                            switch plAspect {
                            case "fill", "none": return 1
                            default: return min(sx, sy)
                            }
                        }()
                        func mapX(_ x: Double) -> CGFloat {
                            if plAspect == "none" { return CGFloat(x - minX) + pad }
                            if plAspect == "fill" { return pad + CGFloat(x - minX) * sx }
                            return pad + CGFloat(x - minX) * scale
                        }
                        func mapY(_ y: Double) -> CGFloat {
                            if plAspect == "none" { return CGFloat(y - minY) + pad }
                            if plAspect == "fill" { return pad + CGFloat(y - minY) * sy }
                            return pad + CGFloat(y - minY) * scale
                        }
                        path.move(to: CGPoint(x: mapX(plCoords[0].0), y: mapY(plCoords[0].1)))
                        for c in plCoords.dropFirst() {
                            path.addLine(to: CGPoint(x: mapX(c.0), y: mapY(c.1)))
                        }
                    }
                    .stroke(plStroke, style: StrokeStyle(lineWidth: plThick, lineJoin: plJoin))
                    .frame(width: plW, height: plH)
                )
            }
        case "WebView":
            // HOST_PARITY: WebViewSource — MAUI WebView source: via WKWebView.
            let webSrc = ssAsString(node.props["source"] ?? "about:blank")
            #if canImport(WebKit) && canImport(UIKit)
            base = AnyView(SsWebView(source: webSrc).frame(minHeight: 200))
            #else
            base = AnyView(Text(webSrc).frame(minHeight: 200))
            #endif
        case "TabBar":
            // HOST_PARITY: TabBarSelectionSlide — MAUI TabbedPage bar; selection animates.
            base = AnyView(SsTabBar(node: node))
        case "GraphicsView":
            // HOST_PARITY: GraphicsViewAnalogClock — MAUI GraphicsDrawable clock (live DateTime).
            let gw = CGFloat(ssDouble(node.props["width"] ?? 300))
            let gh = CGFloat(ssDouble(node.props["height"] ?? 300))
            base = AnyView(SsAnalogClock().frame(width: gw, height: gh))
        case "ScrollView":
            let horizontal = ssAsString(node.props["orientation"] ?? "").lowercased().contains("horizontal")
            let hVis = ssAsString(node.props["horizontalScrollBarVisibility"] ?? "").lowercased()
            let vVis = ssAsString(node.props["verticalScrollBarVisibility"] ?? "").lowercased()
            if horizontal {
                // HOST_PARITY: CarouselIndicatorPosition — carouselPosition:/onCarouselPosition:
                let hasPager = node.props["carouselPosition"] != nil || node.props["onCarouselPosition"] != nil
                if hasPager {
                    base = AnyView(SsCarouselPager(node: node, render: renderNode))
                } else {
                    let showH = hVis == "always" || hVis == "visible"
                    base = AnyView(SwiftUI.ScrollView(.horizontal, showsIndicators: showH) {
                        HStack(alignment: .top, spacing: CGFloat(ssDouble(node.props["spacing"] ?? 8))) {
                            ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                                renderNode(child)
                            }
                        }
                    })
                }
            } else {
                let showV = vVis != "never" && vVis != "hidden"
                base = AnyView(SwiftUI.ScrollView(.vertical, showsIndicators: showV) {
                    VStack(alignment: .leading, spacing: CGFloat(ssDouble(node.props["spacing"] ?? 8))) {
                        ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                            renderNode(child)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                })
            }
        case "Flyout":
            let paneWidth = CGFloat(ssDouble(node.props["paneWidth"] ?? 250))
            let isOpen = ssBool(node.props["isOpen"] ?? nil)
            let pane = node.children.count > 0 ? node.children[0] : nil
            let detail = node.children.count > 1 ? node.children[1] : nil
            let onDismiss = node.props["onDismiss"] ?? nil
            let paneView: AnyView? = (pane != nil && !(pane!.kind.isEmpty)) ? renderNode(pane!) : nil
            let detailView: AnyView? = (detail != nil && !(detail!.kind.isEmpty)) ? renderNode(detail!) : nil
            // Stable id keeps SsFlyoutHost @State across model-only MVU rebuilds.
            base = AnyView(SsFlyoutHost(
                isOpen: isOpen,
                paneWidth: paneWidth,
                pane: paneView,
                detail: detailView,
                onDismiss: onDismiss
            ).id("ss-flyout"))
        case "Label":
            let text = ssAsString(node.props["text"] ?? "")
            let size = CGFloat(ssDouble(node.props["fontSize"] ?? 16))
            let weight: Font.Weight = ssBool(node.props["bold"] ?? nil) ? .bold : .regular
            let family = ssAsString(node.props["fontFamily"] ?? "")
            let font: Font = family.isEmpty
                ? .system(size: size, weight: weight)
                : .custom(ssIosFontName(family), size: size)
            // MAUI / iOS label primary when color is omitted.
            let fg = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 28.0/255.0, green: 28.0/255.0, blue: 30.0/255.0)
            var txt = Text(text).font(font).foregroundColor(fg)
            if ssBool(node.props["italic"] ?? nil) { txt = txt.italic() }
            base = AnyView(txt)
        case "CheckBox":
            let checked = ssBool(node.props["isChecked"] ?? nil) || ssBool(node.props["isOn"] ?? nil)
            let onChange = node.props["onChange"] ?? nil
            let accent = ssColor(node.props["foregroundColor"] ?? nil)
                ?? Color(red: 81.0/255.0, green: 43.0/255.0, blue: 212.0/255.0)
            base = AnyView(
                SwiftUI.Button(action: { _ = ssCallBlock(onChange, !checked) }) {
                    ZStack {
                        RoundedRectangle(cornerRadius: 4)
                            .fill(checked ? accent : Color.clear)
                            .overlay(RoundedRectangle(cornerRadius: 4).stroke(accent, lineWidth: 2))
                            .frame(width: 22, height: 22)
                        if checked {
                            Image(systemName: "checkmark")
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(.white)
                        }
                    }
                }
                .buttonStyle(.plain)
            )
        case "RadioButton":
            // HOST_PARITY: RadioButtonControl
            let rbChecked = ssBool(node.props["isChecked"] ?? nil) || ssBool(node.props["isOn"] ?? nil)
            let rbLabel = ssAsString(node.props["text"] ?? "")
            let rbOnChange = node.props["onChange"] ?? nil
            let rbAccent = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 81.0/255.0, green: 43.0/255.0, blue: 212.0/255.0)
            let rbFg = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 23.0/255.0, green: 21.0/255.0, blue: 31.0/255.0)
            base = AnyView(
                SwiftUI.Button(action: {
                    if !rbChecked && rbOnChange != nil { _ = ssCallBlock(rbOnChange, true) }
                }) {
                    HStack(spacing: 10) {
                        ZStack {
                            Circle()
                                .stroke(rbChecked ? rbAccent : Color.gray, lineWidth: 2)
                                .frame(width: 20, height: 20)
                            if rbChecked {
                                Circle()
                                    .fill(rbAccent)
                                    .frame(width: 10, height: 10)
                            }
                        }
                        if !rbLabel.isEmpty {
                            Text(rbLabel)
                                .font(.system(size: 16))
                                .foregroundColor(rbFg)
                        }
                        Spacer(minLength: 0)
                    }
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
            )
        case "DatePicker":
            base = AnyView(SsDatePickerView(node: node))
        case "TimePicker":
            base = AnyView(SsTimePickerView(node: node))
        case "Picker":
            base = AnyView(SsPickerView(node: node))
        case "Stepper":
            base = AnyView(SsStepperView(node: node))
        case "DoughnutChart":
            base = AnyView(SsDoughnutChart(node: node))
        case "Button":
            let title = ssAsString(node.props["text"] ?? "Button")
            let onTap = node.props["onTap"] ?? nil
            let stretch = ssAsString(node.props["alignment"] ?? "").lowercased().contains("stretch")
            let fontSize = ssDouble(node.props["fontSize"] ?? 0)
            let size = CGFloat(fontSize > 0 ? fontSize : 16)
            let weight: Font.Weight = ssBool(node.props["bold"] ?? nil) ? .bold : .regular
            // Mac Catalyst / default MAUI Button: system-blue text when no color is set.
            let fg = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 0, green: 122.0/255.0, blue: 1.0)
            base = AnyView(
                SwiftUI.Button(action: { _ = ssCallBlock(onTap) }) {
                    Text(title)
                        .font(.system(size: size, weight: weight))
                        .foregroundColor(fg)
                        .frame(maxWidth: stretch ? .infinity : nil, alignment: .center)
                }
                .buttonStyle(.plain)
            )
        case "TextField":
            let currentText = ssAsString(node.props["text"] ?? "")
            let placeholder = ssAsString(node.props["placeholder"] ?? "")
            let onChange = node.props["onChange"] ?? nil
            let onSubmit = node.props["onSubmit"] ?? nil
            // HOST_PARITY: EditorMultilineTop
            let isMultiline = ssBool(node.props["multiline"] ?? nil) || ssBool(node.props["acceptsReturn"] ?? nil)
            let isSearchBar = ssBool(node.props["searchBar"] ?? nil)
            let idleBorder = ssColor((node.props["borderColor"] ?? nil) ?? (node.props["stroke"] ?? nil))
            let focusBorder = ssColor(node.props["focusBorderColor"] ?? nil)
            let binding = Binding<String>(
                get: { currentText },
                set: { newVal in _ = ssCallBlock(onChange, newVal) }
            )
            base = AnyView(FocusBorderTextField(
                placeholder: placeholder,
                text: binding,
                idleBorder: idleBorder,
                focusBorder: focusBorder,
                onSubmit: { _ = ssCallBlock(onSubmit) },
                multiline: isMultiline,
                searchBar: isSearchBar
            ))
        case "Image", "ImageButton":
            // HOST_PARITY: ImageHeightOnlyAspect — height-only keeps aspect (no forced 56pt width).
            let src = ssAsString(node.props["source"] ?? "")
            let leaf = (src as NSString).lastPathComponent
            let name = (leaf as NSString).deletingPathExtension
            let onTap = node.props["onTap"] ?? nil
            let hasW = node.props["width"] != nil
            let hasH = node.props["height"] != nil
            let imgW = hasW ? CGFloat(ssDouble(node.props["width"]!)) : nil
            let imgH = hasH ? CGFloat(ssDouble(node.props["height"]!)) : nil
            var img = AnyView(
                Image(name.isEmpty ? "dotnet_bot" : name)
                    .resizable()
                    .scaledToFit()
                    .frame(width: imgW, height: imgH)
            )
            if onTap != nil {
                img = AnyView(img.onTapGesture { _ = ssCallBlock(onTap) })
            }
            base = img
        case "Switch":
            let currentOn = ssBool(node.props["isOn"] ?? nil)
            let label = ssAsString(node.props["text"] ?? "")
            let onChange = node.props["onChange"] ?? nil
            let binding = Binding<Bool>(
                get: { currentOn },
                set: { newVal in _ = ssCallBlock(onChange, newVal) }
            )
            base = AnyView(SwiftUI.Toggle(label, isOn: binding))
        case "Spinner", "ActivityIndicator":
            // HOST_PARITY: ActivityIndicatorIsRunning — MAUI IsRunning circular spinner (Spinner kind).
            let running = ssBool(node.props["isRunning"] ?? nil)
            let tint = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 81.0/255.0, green: 43.0/255.0, blue: 212.0/255.0)
            if running {
                base = AnyView(
                    ProgressView()
                        .progressViewStyle(CircularProgressViewStyle(tint: tint))
                        .frame(width: 36, height: 36)
                )
            } else {
                base = AnyView(Color.clear.frame(width: 36, height: 36))
            }
        case "ListView":
            let items = ((node.props["items"] ?? nil) as? [Any?]) ?? []
            let onSelect = (node.props["onSelect"] ?? nil) ?? (node.props["onTap"] ?? nil)
            let selected = ssAsString(node.props["selectedItem"] ?? "")
            // MAUI ListView rows with hairline separators and gray selection.
            base = AnyView(
                VStack(alignment: .leading, spacing: 0) {
                    ForEach(Array(items.enumerated()), id: \.offset) { idx, item in
                        let label = ssAsString(item)
                        let isSelected = !selected.isEmpty && label == selected
                        HStack {
                            Text(label)
                                .font(.system(size: 17))
                                .foregroundColor(Color(red: 28.0/255.0, green: 28.0/255.0, blue: 30.0/255.0))
                            Spacer()
                        }
                        .padding(.horizontal, 16)
                        .padding(.vertical, 12)
                        .frame(minHeight: 44)
                        .background(isSelected
                            ? Color(red: 229.0/255.0, green: 229.0/255.0, blue: 234.0/255.0)
                            : Color.white)
                        .overlay(alignment: .bottom) {
                            if idx < items.count - 1 {
                                Rectangle()
                                    .fill(Color(red: 198.0/255.0, green: 198.0/255.0, blue: 200.0/255.0))
                                    .frame(height: 1)
                            }
                        }
                        .contentShape(Rectangle())
                        .onTapGesture {
                            if onSelect != nil { _ = ssCallBlock(onSelect, item) }
                        }
                    }
                }
                .background(Color.white)
            )
        case "Spacer":
            let minLen = (node.props["minLength"] ?? nil).map { CGFloat(ssDouble($0)) }
            base = AnyView(SwiftUI.Spacer(minLength: minLen))
        default:
            base = AnyView(Text("[\(node.kind)]"))
        }

        var styled = base
        // Mac Catalyst MAUI Button: transparent fill by default; white fill gets a hairline border.
        let isButton = node.kind == "Button"
        if let pad = ssEdgeInsets(node.props["padding"] ?? nil) {
            styled = AnyView(styled.padding(pad))
        } else if isButton {
            styled = AnyView(styled.padding(EdgeInsets(top: 6, leading: 8, bottom: 6, trailing: 8)))
        }
        let boxW: CGFloat? = (node.props["width"] ?? nil).map { CGFloat(ssDouble($0)) }
        let boxH: CGFloat? = (node.props["height"] ?? nil).map { CGFloat(ssDouble($0)) }
        if boxW != nil || boxH != nil {
            styled = AnyView(styled.frame(width: boxW, height: boxH, alignment: .leading))
        }
        // Cards and columns fill the page width. An explicit width (project card 200)
        // stays fixed. A horizontal scroll proposes unbounded width, so maxWidth
        // infinity there keeps the card's own width.
        let fillWidth = boxW == nil && (node.kind == "VerticalStack" || node.kind == "Card"
            || (isButton && ssAsString(node.props["alignment"] ?? "").lowercased().contains("stretch")))
        if fillWidth {
            styled = AnyView(styled.frame(maxWidth: .infinity, alignment: .leading))
        }
        if let start = ssColor(node.props["backgroundBrushStart"] ?? node.props["fillStart"] ?? nil),
           let end = ssColor(node.props["backgroundBrushEnd"] ?? node.props["fillEnd"] ?? nil) {
            let mid = ssColor(node.props["backgroundBrushMid"] ?? node.props["fillMid"] ?? nil)
            let stops: [Color] = mid != nil ? [start, mid!, end] : [start, end]
            let kind = ssAsString(node.props["fillKind"] ?? node.props["backgroundBrushKind"] ?? "").lowercased()
            if kind.contains("radial") {
                styled = AnyView(styled.background(
                    RadialGradient(colors: stops, center: .center, startRadius: 0, endRadius: 240)
                ))
            } else {
                styled = AnyView(styled.background(
                    LinearGradient(colors: stops, startPoint: .topLeading, endPoint: .bottomTrailing)
                ))
            }
        } else if let bg = ssColor(node.props["backgroundColor"] ?? nil) {
            styled = AnyView(styled.background(bg))
        } else if isButton {
            styled = AnyView(styled.background(Color.clear))
        }
        if let radius = node.props["cornerRadius"] ?? nil {
            // HOST_PARITY: BorderAsymmetricCornerRadius
            // MAUI CornerRadius string TL,TR,BL,BR → UnevenRoundedRectangle.
            styled = AnyView(styled.clipShape(ssCornerShape(radius)))
        }
        // Margin sits outside the sized, painted box (the + button stays 60×60).
        if let margin = ssEdgeInsets(node.props["margin"] ?? nil) {
            styled = AnyView(styled.padding(margin))
        }
        if let opacity = node.props["opacity"] ?? nil {
            styled = AnyView(styled.opacity(ssDouble(opacity)))
        }
        if let tap = node.props["onTap"] ?? nil,
           node.kind != "Button", node.kind != "Hamburger", node.kind != "CheckBox", node.kind != "RadioButton" {
            styled = AnyView(styled.contentShape(Rectangle()).onTapGesture { _ = ssCallBlock(tap) })
        }
        return styled
    }
}

@MainActor
public final class TalkDSLMVUStore: ObservableObject {
    private struct ActiveSubEntry {
        let ms: Int
        let msgSig: String
        let task: _Concurrency.Task<Void, Never>
    }

    public let app: TalkDSLMVUApp
    @Published public private(set) var model: Any?
    private var activeCmds: [String: _Concurrency.Task<Void, Never>] = [:]
    private var activeSubs: [String: ActiveSubEntry] = [:]
    private var isDisposed = false

    public init(app: TalkDSLMVUApp) {
        self.app = app
        let (initModel, initCmd) = TalkDSLTransition.unwrap(app.initModel())
        self.model = initModel
        reconcileSubscriptions(app.subscriptions(initModel))
        execute(initCmd)
    }

    public func dispatch(_ msg: Any?) {
        guard !isDisposed else { return }
        let (nextModel, nextCmd) = TalkDSLTransition.unwrap(app.update(msg, model: model))
        self.model = nextModel
        reconcileSubscriptions(app.subscriptions(nextModel))
        execute(nextCmd)
    }

    public func reconcileSubscriptions(_ rawSub: Any?) {
        guard !isDisposed else { return }
        let sub = (rawSub as? TalkDSLSub) ?? .none
        let desired = sub.flattenByKey()

        for key in Array(activeSubs.keys) where desired[key] == nil {
            activeSubs.removeValue(forKey: key)?.task.cancel()
        }

        for (key, spec) in desired {
            let sig = ssAsString(spec.msg)
            if let existing = activeSubs[key], existing.ms == spec.ms && existing.msgSig == sig {
                continue
            }
            activeSubs.removeValue(forKey: key)?.task.cancel()
            let intervalNs = UInt64(max(10, spec.ms)) * 1_000_000
            let msgToSend = spec.msg
            let t = _Concurrency.Task { @MainActor [weak self] in
                while !_Concurrency.Task.isCancelled {
                    do {
                        try await _Concurrency.Task.sleep(nanoseconds: intervalNs)
                    } catch {
                        return
                    }
                    guard !_Concurrency.Task.isCancelled, let self, !self.isDisposed else { return }
                    self.dispatch(msgToSend)
                }
            }
            activeSubs[key] = ActiveSubEntry(ms: spec.ms, msgSig: sig, task: t)
        }
    }

    public func execute(_ cmd: TalkDSLCmd) {
        guard !isDisposed else { return }
        switch cmd {
        case .none:
            return
        case .ofMsg(let msg):
            _Concurrency.Task { @MainActor [weak self] in
                self?.dispatch(msg)
            }
        case .batch(let cmds):
            for c in cmds { execute(c) }
        case .cancel(let key):
            activeCmds.removeValue(forKey: key)?.cancel()
        case .animate(let key):
            // Host chrome for animationKey: / Cmd animate: (scale, fade, slideInFromRight / slideInFromLeft).
            // MAUI NavigationPage PushAsync → slideInFromRight; PopAsync → slideInFromLeft.
            TalkDSLAnimChrome.play(key: key)
            break
        case .swipe(let key, let position):
            // Cmd swipe:to: — same path as a finger swipe on the keyed carousel (TabView page).
            TalkDSLSwipeChrome.play(key: key, position: position)
            break
        case .delay(let ms, let key, let msg):
            let trackKey = key ?? "__anon_\(UUID().uuidString)"
            if let k = key { activeCmds.removeValue(forKey: k)?.cancel() }
            let t = _Concurrency.Task { @MainActor [weak self] in
                defer { self?.activeCmds.removeValue(forKey: trackKey) }
                do {
                    try await _Concurrency.Task.sleep(nanoseconds: UInt64(ms) * 1_000_000)
                } catch {
                    return
                }
                guard !_Concurrency.Task.isCancelled, let self, !self.isDisposed else { return }
                self.dispatch(msg)
            }
            activeCmds[trackKey] = t
        case .runBlock(let work, let key, let onSuccess, let onError):
            let trackKey = key ?? "__anon_\(UUID().uuidString)"
            if let k = key { activeCmds.removeValue(forKey: k)?.cancel() }
            let t = _Concurrency.Task { @MainActor [weak self] in
                defer { self?.activeCmds.removeValue(forKey: trackKey) }
                let worker = _Concurrency.Task.detached(priority: .userInitiated) { () -> Any? in
                    return ssCallBlock(work)
                }
                let val = await withTaskCancellationHandler {
                    await worker.value
                } onCancel: {
                    worker.cancel()
                }
                guard !_Concurrency.Task.isCancelled, let self, !self.isDisposed else { return }
                if onSuccess != nil, let nextMsg = ssCallBlock(onSuccess, val) {
                    self.dispatch(nextMsg)
                } else if onError == nil {
                    return
                }
            }
            activeCmds[trackKey] = t
        case .runTask(let stTask, let key, let onSuccess, let onError):
            let trackKey = key ?? "__anon_\(UUID().uuidString)"
            if let k = key { activeCmds.removeValue(forKey: k)?.cancel() }
            let t = _Concurrency.Task { @MainActor [weak self] in
                defer { self?.activeCmds.removeValue(forKey: trackKey) }
                do {
                    let val = try await withTaskCancellationHandler {
                        try await stTask.handle.value
                    } onCancel: {
                        stTask.cancel()
                    }
                    guard !_Concurrency.Task.isCancelled, let self, !self.isDisposed else { return }
                    if onSuccess != nil, let nextMsg = ssCallBlock(onSuccess, val) {
                        self.dispatch(nextMsg)
                    }
                } catch is CancellationError {
                    return
                } catch {
                    guard !_Concurrency.Task.isCancelled, let self, !self.isDisposed else { return }
                    if onError != nil, let errMsg = ssCallBlock(onError, TalkDSLTask.unwrapError(error)) {
                        self.dispatch(errMsg)
                    }
                }
            }
            activeCmds[trackKey] = t
        }
    }

    public func cancelAll() {
        isDisposed = true
        for (_, t) in activeCmds { t.cancel() }
        activeCmds.removeAll()
        for (_, entry) in activeSubs { entry.task.cancel() }
        activeSubs.removeAll()
    }
}

public struct TalkDSLMVUHostView: View {
    @StateObject private var store: TalkDSLMVUStore

    public init(app: TalkDSLMVUApp) {
        self._store = StateObject(wrappedValue: TalkDSLMVUStore(app: app))
    }

    public var body: some View {
        let dispatch: (Any?) -> Any? = { msg in
            store.dispatch(msg)
            return nil
        }
        Group {
            if let widget = store.app.view(store.model, dispatch: dispatch) as? TalkDSLWidget {
                TalkDSLWidgetView(widget)
            } else {
                Text("TalkDSL App")
            }
        }
        .onDisappear {
            store.cancelAll()
        }
    }
}
#endif


// MARK: - Canonical AppIr Primitive Schema Types & Bindings

public enum AppIrErrorKind: String, Error, Sendable, Equatable, Hashable {
    case none
    case invalidArgument
    case notFound
    case permissionDenied
    case cancelled
    case timeout
    case networkError
    case httpStatusError
    case ioError
    case cryptoError
    case formatError
    case unsupportedOperation
}

public struct AppIrError: Error, Sendable, Equatable {
    public let kind: AppIrErrorKind
    public let detail: String?

    public init(_ kind: AppIrErrorKind, detail: String? = nil) {
        self.kind = kind
        self.detail = detail
    }
}

public struct AppIrUnit: Sendable, Equatable {
    public static let value = AppIrUnit()
    public init() {}
}

public enum TalkDSLPrimitives {
    public static func pricingCalculateTax(amount: Double, taxRate: Double) -> Result<Double, AppIrError> {
        guard amount.isFinite, taxRate.isFinite else {
            return .failure(AppIrError(.invalidArgument, detail: "Amount and taxRate must be finite."))
        }
        let rounded = (amount * (1.0 + taxRate) * 100.0).rounded() / 100.0
        return .success(rounded)
    }

    public static func osEnv(name: String) -> Result<String?, AppIrError> {
        guard !name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            return .failure(AppIrError(.invalidArgument, detail: "Variable name is required."))
        }
        let value: String? = ProcessInfo.processInfo.environment[name]
        return .success(value)
    }

    public static func syncEnqueueRecord(entityId: String, payloadJson: String) -> Result<String, AppIrError> {
        guard !entityId.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            return .failure(AppIrError(.invalidArgument, detail: "EntityId is required."))
        }
        return .success("QUEUED[\(entityId)] -> local (\(payloadJson))")
    }

    public static func transcriptShow(message: String) -> Result<AppIrUnit, AppIrError> {
        print(message)
        return .success(.value)
    }

    public static func screenWidth() -> Result<Int64, AppIrError> { .success(1024) }
    public static func screenHeight() -> Result<Int64, AppIrError> { .success(768) }
    public static func speechLocales() -> Result<[String], AppIrError> {
        .success(["en-US", "en-GB", "de-DE", "fr-FR", "es-ES", "it-IT", "ja-JP", "zh-CN"])
    }

    public static func toRuntimeOption<T>(_ value: T?) -> TalkDSLOption {
        value.map { TalkDSLOption.some($0) } ?? TalkDSLOption.none
    }

    public static func toRuntimeResult<T>(_ result: Result<T, AppIrError>) -> TalkDSLResult {
        switch result {
        case .success(let value):
            return TalkDSLResult.ok(value)
        case .failure(let err):
            return TalkDSLResult.error(err.detail ?? err.kind.rawValue)
        }
    }
    public static let registeredContracts: [String] = [
        "io.talkdsl.http.Get",
        "io.talkdsl.http.GetBytes",
        "io.talkdsl.http.Post",
        "io.talkdsl.os.Env",
        "io.talkdsl.io.TranscriptShow",
        "io.talkdsl.io.TranscriptShowCr",
        "io.talkdsl.io.TranscriptCr",
        "io.talkdsl.io.TranscriptClear",
        "io.talkdsl.random.RgbHex",
        "io.talkdsl.random.RandomRgbHex",
        "io.talkdsl.storage.PickFolder",
        "io.talkdsl.storage.PickFolderInitial",
        "io.talkdsl.storage.CountFiles",
        "io.talkdsl.speech.Listen",
        "io.talkdsl.speech.Stop",
        "io.talkdsl.speech.Locales",
        "io.talkdsl.speech.Speak",
        "io.talkdsl.speech.SpeakLocale",
        "io.talkdsl.ui.ScreenWidth",
        "io.talkdsl.ui.ScreenHeight",
        "io.talkdsl.ui.ScreenOrientation",
        "io.talkdsl.ui.ScreenSizeClass",
        "io.talkdsl.pricing.CalculateTax",
        "io.talkdsl.crypto.SealSecret",
        "io.talkdsl.sync.EnqueueRecord",
    ]
}
public enum Msg: Equatable {
    case addSample
    case cancelAll
    case cancelJob
    case clearBanner
    case closeMenu
    case decrement
    case error
    case fetchHttp
    case httpFailed
    case httpLoaded
    case increment
    case jobDone
    case jobFailed
    case payload
    case removeLast
    case runJob
    case showHome
    case showSettings
    case startTimer
    case tick
    case timerDone
    case toggle
    case toggleMenu
    case type
    case value
}

open class CounterApp: TalkDSLMVUApp {

    open override func initModel() -> Any? {
        return ssDict([(TalkDSLSymbol("count"), 0), (TalkDSLSymbol("step"), 1)])
    }

    open override func update(_ msg: Any?, model: Any?) -> Any? {
        var count: Any? = nil
        var step: Any? = nil
        count = ssAt(model, TalkDSLSymbol("count"))
        step = ssAt(model, TalkDSLSymbol("step"))
        if ssBool(ssEq(msg, Msg.increment)) {
            return ssAtPutImmutable(model, TalkDSLSymbol("count"), ssAdd(count, step))
        }
        if ssBool(ssEq(msg, Msg.decrement)) {
            return ssAtPutImmutable(model, TalkDSLSymbol("count"), ssSub(count, step))
        }
        return model
    }

    open override func view(_ model: Any?, dispatch: Any?) -> Any? {
        return { () -> Any? in let _r1: Any? = TalkDSLWidget("VerticalStack"); _ = ssWidgetProp(_r1, "text", ssAsString(ssAt(model, TalkDSLSymbol("count")))); _ = ssWidgetProp(_r1, "spacing", 16); _ = ssWidgetProp(_r1, "padding", 24); _ = ssWidgetProp(_r1, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.decrement) }); _ = ssWidgetAdd(_r1, { () -> Any? in let _r2: Any? = TalkDSLWidget("Label"); _ = ssWidgetProp(_r2, "text", ssConcat("Count: ", ssAsString(ssAt(model, TalkDSLSymbol("count"))))); _ = ssWidgetProp(_r2, "fontSize", 28); _ = ssWidgetFlag(_r2, "bold"); return _r2 }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r3: Any? = TalkDSLWidget("HorizontalStack"); _ = ssWidgetProp(_r3, "spacing", 20); _ = ssWidgetAdd(_r3, { () -> Any? in let _r4: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r4, "text", "-"); _ = ssWidgetProp(_r4, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.decrement) }); return _r4 }()); _ = ssWidgetAdd(_r3, { () -> Any? in let _r5: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r5, "text", "+"); _ = ssWidgetProp(_r5, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.increment) }); return _r5 }()); return _r3 }()); return _r1 }()
    }
}

open class TodoApp: TalkDSLMVUApp {

    open override func initModel() -> Any? {
        return ssDict([(TalkDSLSymbol("items"), [Any?](["Design TalkDSL AST", "Extract Native Project", "Ship Zero-Bridge App"]))])
    }

    open override func update(_ msg: Any?, model: Any?) -> Any? {
        var items: Any? = nil
        items = ssAt(model, TalkDSLSymbol("items"))
        return ssMatch(msg, [(Msg.addSample, { () -> Any? in return ssAtPutImmutable(model, TalkDSLSymbol("items"), ssAddImmutable(items, "New Task Item")) }), (Msg.removeLast, { () -> Any? in return ssAtPutImmutable(model, TalkDSLSymbol("items"), ssRemoveAtImmutable(items, ssSize(items))) }), (TalkDSLSymbol("_"), { () -> Any? in return model })])
    }

    open override func view(_ model: Any?, dispatch: Any?) -> Any? {
        return { () -> Any? in let _r1: Any? = TalkDSLWidget("VerticalStack"); _ = ssWidgetProp(_r1, "spacing", 14); _ = ssWidgetProp(_r1, "padding", 20); _ = ssWidgetAdd(_r1, { () -> Any? in let _r2: Any? = TalkDSLWidget("Label"); _ = ssWidgetProp(_r2, "text", "TalkDSL Todo List"); _ = ssWidgetProp(_r2, "fontSize", 24); return ssWidgetFlag(_r2, "bold") }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r3: Any? = TalkDSLWidget("HorizontalStack"); _ = ssWidgetProp(_r3, "spacing", 10); _ = ssWidgetAdd(_r3, { () -> Any? in let _r4: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r4, "text", "+ Add Task"); return ssWidgetProp(_r4, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.addSample) }) }()); _ = ssWidgetAdd(_r3, { () -> Any? in let _r5: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r5, "text", "Remove Last"); return ssWidgetProp(_r5, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.removeLast) }) }()); return _r3 }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r6: Any? = TalkDSLWidget("ListView"); _ = ssWidgetProp(_r6, "items", ssAt(model, TalkDSLSymbol("items"))); return ssWidgetProp(_r6, "spacing", 8) }()); return _r1 }()
    }
}

open class CheckoutService: TalkDSLObject {
    public var lastTotal: Any? = nil
    public var lastSyncReceipt: Any? = nil

    open func sealSessionToken(_ token: Any?) -> Any? {
        var vault: Any? = nil
        vault = BiometricVault()
        return (vault as! BiometricVault).sealSecret(ssAsString(token), keySeed: ssAsString("device-key"))
    }

    open func processOrderAmount(_ amount: Any?, taxRate rate: Any?, userId uid: Any?) -> Any? {
        var total: Any? = nil
        var syncEngine: Any? = nil
        total = ss_calculate_tax(amount, rate)
        self.lastTotal = total
        syncEngine = OfflineSyncEngine()
        self.lastSyncReceipt = OfflineSyncEngine(endpointUrl: "https://api.example.com").enqueueRecord(entityId: uid, payloadJson: "{\"status\":\"paid\"}")
        return self.lastSyncReceipt
    }
}

open class MyCounterApp: CounterApp {

    open override func view(_ model: Any?, dispatch: Any?) -> Any? {
        return { () -> Any? in let _r1: Any? = super.view(model, dispatch: dispatch); _ = ssWidgetProp(_r1, "backgroundColor", TalkDSLSymbol("blue")); return _r1 }()
    }
}

open class AsyncDemoApp: TalkDSLMVUApp {

    open override func initModel() -> Any? {
        return ssDict([(TalkDSLSymbol("status"), "Idle"), (TalkDSLSymbol("ticks"), 0), (TalkDSLSymbol("response"), "Click Start Timer or Fetch HTTP")])
    }

    open override func update(_ msg: Any?, model: Any?) -> Any? {
        var rawType: Any? = nil
        var msgType: Any? = nil
        rawType = ssAt(msg, Msg.type)
        msgType = (ssBool(ssEq(rawType, nil)) ? ssCallBlock({ () -> Any? in return msg }) : ssCallBlock({ () -> Any? in return rawType }))
        return ssMatch(msgType, [(Msg.startTimer, { () -> Any? in return ssWithCmd(ssAtPutImmutable(model, TalkDSLSymbol("status"), "Timer running (800ms)..."), TalkDSLCmd.fromDelay(800, key: TalkDSLSymbol("timer"), msg: Msg.timerDone)) }), (Msg.timerDone, { () -> Any? in return ssAtPutImmutable(ssAtPutImmutable(model, TalkDSLSymbol("status"), "Timer completed"), TalkDSLSymbol("ticks"), ssAdd(ssAt(model, TalkDSLSymbol("ticks")), 1)) }), (Msg.fetchHttp, { () -> Any? in return ssWithCmd(ssAtPutImmutable(model, TalkDSLSymbol("status"), "Fetching https://httpbin.org/uuid ..."), ssTaskToCmd(TalkDSLHttp.get("https://httpbin.org/uuid"), Msg.fetchHttp, { (body: Any?) -> Any? in return ssDict([(Msg.type, Msg.httpLoaded), (Msg.payload, body)]) }, { (err: Any?) -> Any? in return ssDict([(Msg.type, Msg.httpFailed), (Msg.error, err)]) })) }), (Msg.httpLoaded, { () -> Any? in return ssAtPutImmutable(ssAtPutImmutable(model, TalkDSLSymbol("status"), "HTTP Loaded"), TalkDSLSymbol("response"), ssAt(msg, Msg.payload)) }), (Msg.httpFailed, { () -> Any? in return ssAtPutImmutable(ssAtPutImmutable(model, TalkDSLSymbol("status"), "HTTP Error"), TalkDSLSymbol("response"), ssAt(msg, Msg.error)) }), (Msg.cancelAll, { () -> Any? in return ssWithCmd(ssAtPutImmutable(model, TalkDSLSymbol("status"), "Cancelled in-flight commands"), TalkDSLCmd.fromBatch([Any?]([TalkDSLCmd.fromCancel(TalkDSLSymbol("timer")), TalkDSLCmd.fromCancel(Msg.fetchHttp)]))) }), (TalkDSLSymbol("_"), { () -> Any? in return model })])
    }

    open override func view(_ model: Any?, dispatch: Any?) -> Any? {
        return { () -> Any? in let _r1: Any? = TalkDSLWidget("VerticalStack"); _ = ssWidgetProp(_r1, "spacing", 14); _ = ssWidgetProp(_r1, "padding", 20); _ = ssWidgetAdd(_r1, { () -> Any? in let _r2: Any? = TalkDSLWidget("Label"); _ = ssWidgetProp(_r2, "text", "TalkDSL Async MVU Demo"); _ = ssWidgetProp(_r2, "fontSize", 24); return ssWidgetFlag(_r2, "bold") }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r3: Any? = TalkDSLWidget("Label"); _ = ssWidgetProp(_r3, "text", ssConcat("Status: ", ssAsString(ssAt(model, TalkDSLSymbol("status"))))); return ssWidgetProp(_r3, "fontSize", 16) }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r4: Any? = TalkDSLWidget("Label"); _ = ssWidgetProp(_r4, "text", ssConcat("Completed Timers: ", ssAsString(ssAt(model, TalkDSLSymbol("ticks"))))); return ssWidgetProp(_r4, "fontSize", 16) }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r5: Any? = TalkDSLWidget("Label"); _ = ssWidgetProp(_r5, "text", ssConcat("Response: ", ssAsString(ssAt(model, TalkDSLSymbol("response"))))); return ssWidgetProp(_r5, "fontSize", 14) }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r6: Any? = TalkDSLWidget("HorizontalStack"); _ = ssWidgetProp(_r6, "spacing", 10); _ = ssWidgetAdd(_r6, { () -> Any? in let _r7: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r7, "text", "Start Timer (800ms)"); return ssWidgetProp(_r7, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.startTimer) }) }()); _ = ssWidgetAdd(_r6, { () -> Any? in let _r8: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r8, "text", "Fetch HTTP"); return ssWidgetProp(_r8, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.fetchHttp) }) }()); _ = ssWidgetAdd(_r6, { () -> Any? in let _r9: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r9, "text", "Cancel Active"); return ssWidgetProp(_r9, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.cancelAll) }) }()); return _r6 }()); return _r1 }()
    }
}

open class AsyncTimerApp: TalkDSLMVUApp {

    open override func initModel() -> Any? {
        return ssDict([(TalkDSLSymbol("running"), false), (TalkDSLSymbol("seconds"), 0), (TalkDSLSymbol("banner"), "Ready"), (TalkDSLSymbol("result"), "None")])
    }

    open override func subscriptions(_ model: Any?) -> Any? {
        if ssBool(ssAt(model, TalkDSLSymbol("running"))) {
            return TalkDSLSub.fromEvery(TalkDSLSymbol("clock"), ms: 1000, msg: Msg.tick)
        }
        return TalkDSLSub.none
    }

    open override func update(_ msg: Any?, model: Any?) -> Any? {
        var rawType: Any? = nil
        var msgType: Any? = nil
        rawType = ssAt(msg, Msg.type)
        msgType = (ssBool(ssEq(rawType, nil)) ? ssCallBlock({ () -> Any? in return msg }) : ssCallBlock({ () -> Any? in return rawType }))
        return ssMatch(msgType, [(Msg.toggle, { () -> Any? in var nextRunning: Any? = nil; nextRunning = (ssBool(ssAt(model, TalkDSLSymbol("running"))) ? ssCallBlock({ () -> Any? in return false }) : ssCallBlock({ () -> Any? in return true })); return ssAtPutImmutable(ssAtPutImmutable(model, TalkDSLSymbol("running"), nextRunning), TalkDSLSymbol("banner"), (ssBool(nextRunning) ? ssCallBlock({ () -> Any? in return "Timer running" }) : ssCallBlock({ () -> Any? in return "Timer paused" }))) }), (Msg.tick, { () -> Any? in return ssAtPutImmutable(model, TalkDSLSymbol("seconds"), ssAdd(ssAt(model, TalkDSLSymbol("seconds")), 1)) }), (Msg.runJob, { () -> Any? in return ssWithCmd(ssAtPutImmutable(model, TalkDSLSymbol("banner"), "Computing in background..."), TalkDSLCmd.fromRun({ () -> Any? in return ssMul(ssAdd(100, 25), 4) }, key: TalkDSLSymbol("compute"), onSuccess: { (val: Any?) -> Any? in return ssDict([(Msg.type, Msg.jobDone), (Msg.value, val)]) }, onError: { (err: Any?) -> Any? in return ssDict([(Msg.type, Msg.jobFailed), (Msg.error, err)]) })) }), (Msg.jobDone, { () -> Any? in return ssWithCmd(ssAtPutImmutable(ssAtPutImmutable(model, TalkDSLSymbol("result"), ssAsString(ssAt(msg, Msg.value))), TalkDSLSymbol("banner"), "Background job finished"), TalkDSLCmd.fromDelay(1200, msg: Msg.clearBanner)) }), (Msg.jobFailed, { () -> Any? in return ssAtPutImmutable(ssAtPutImmutable(model, TalkDSLSymbol("result"), ssAsString(ssAt(msg, Msg.error))), TalkDSLSymbol("banner"), "Background job failed") }), (Msg.cancelJob, { () -> Any? in return ssWithCmd(ssAtPutImmutable(model, TalkDSLSymbol("banner"), "Cancelled background job"), TalkDSLCmd.fromBatch([Any?]([TalkDSLCmd.fromCancel(TalkDSLSymbol("compute")), TalkDSLCmd.fromDelay(600, msg: Msg.clearBanner)]))) }), (Msg.clearBanner, { () -> Any? in return ssAtPutImmutable(model, TalkDSLSymbol("banner"), "Ready") }), (TalkDSLSymbol("_"), { () -> Any? in return model })])
    }

    open override func view(_ model: Any?, dispatch: Any?) -> Any? {
        return { () -> Any? in let _r1: Any? = TalkDSLWidget("VerticalStack"); _ = ssWidgetProp(_r1, "spacing", 14); _ = ssWidgetProp(_r1, "padding", 20); _ = ssWidgetAdd(_r1, { () -> Any? in let _r2: Any? = TalkDSLWidget("Label"); _ = ssWidgetProp(_r2, "text", "TalkDSL Multitasking (Cmd + Sub)"); _ = ssWidgetProp(_r2, "fontSize", 22); return ssWidgetFlag(_r2, "bold") }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r3: Any? = TalkDSLWidget("Label"); _ = ssWidgetProp(_r3, "text", ssConcat("Elapsed Seconds: ", ssAsString(ssAt(model, TalkDSLSymbol("seconds"))))); return ssWidgetProp(_r3, "fontSize", 18) }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r4: Any? = TalkDSLWidget("Label"); _ = ssWidgetProp(_r4, "text", ssConcat("Banner: ", ssAsString(ssAt(model, TalkDSLSymbol("banner"))))); return ssWidgetProp(_r4, "fontSize", 15) }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r5: Any? = TalkDSLWidget("Label"); _ = ssWidgetProp(_r5, "text", ssConcat("Last Job Result: ", ssAsString(ssAt(model, TalkDSLSymbol("result"))))); return ssWidgetProp(_r5, "fontSize", 15) }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r6: Any? = TalkDSLWidget("HorizontalStack"); _ = ssWidgetProp(_r6, "spacing", 10); _ = ssWidgetAdd(_r6, { () -> Any? in let _r7: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r7, "text", "Start / Pause Timer"); return ssWidgetProp(_r7, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.toggle) }) }()); _ = ssWidgetAdd(_r6, { () -> Any? in let _r8: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r8, "text", "Run Background Job"); return ssWidgetProp(_r8, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.runJob) }) }()); _ = ssWidgetAdd(_r6, { () -> Any? in let _r9: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r9, "text", "Cancel Job"); return ssWidgetProp(_r9, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.cancelJob) }) }()); return _r6 }()); return _r1 }()
    }
}

open class FlyoutMenuApp: TalkDSLMVUApp {

    open override func initModel() -> Any? {
        return ssDict([(TalkDSLSymbol("menuOpen"), false), (TalkDSLSymbol("page"), "Home")])
    }

    open override func update(_ msg: Any?, model: Any?) -> Any? {
        return ssMatch(msg, [(Msg.toggleMenu, { () -> Any? in return ssAtPutImmutable(model, TalkDSLSymbol("menuOpen"), (ssBool(ssAt(model, TalkDSLSymbol("menuOpen"))) ? ssCallBlock({ () -> Any? in return false }) : ssCallBlock({ () -> Any? in return true }))) }), (Msg.closeMenu, { () -> Any? in return ssAtPutImmutable(model, TalkDSLSymbol("menuOpen"), false) }), (Msg.showHome, { () -> Any? in return ssAtPutImmutable(ssAtPutImmutable(model, TalkDSLSymbol("page"), "Home"), TalkDSLSymbol("menuOpen"), false) }), (Msg.showSettings, { () -> Any? in return ssAtPutImmutable(ssAtPutImmutable(model, TalkDSLSymbol("page"), "Settings"), TalkDSLSymbol("menuOpen"), false) }), (TalkDSLSymbol("_"), { () -> Any? in return model })])
    }

    open override func view(_ model: Any?, dispatch: Any?) -> Any? {
        return { () -> Any? in let _r1: Any? = TalkDSLWidget("Flyout"); _ = ssWidgetProp(_r1, "isOpen", ssAt(model, TalkDSLSymbol("menuOpen"))); _ = ssWidgetProp(_r1, "paneWidth", 250); _ = ssWidgetProp(_r1, "onDismiss", { () -> Any? in return ssCallBlock(dispatch, Msg.closeMenu) }); _ = ssWidgetSetChild(_r1, 0, { () -> Any? in let _r2: Any? = TalkDSLWidget("VerticalStack"); _ = ssWidgetProp(_r2, "spacing", 12); _ = ssWidgetProp(_r2, "padding", 16); _ = ssWidgetProp(_r2, "backgroundColor", "#1E1E2E"); _ = ssWidgetAdd(_r2, { () -> Any? in let _r3: Any? = TalkDSLWidget("Label"); _ = ssWidgetProp(_r3, "text", "Menu"); _ = ssWidgetProp(_r3, "fontSize", 20); _ = ssWidgetFlag(_r3, "bold"); return _r3 }()); _ = ssWidgetAdd(_r2, { () -> Any? in let _r4: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r4, "text", "Home"); _ = ssWidgetProp(_r4, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.showHome) }); return _r4 }()); _ = ssWidgetAdd(_r2, { () -> Any? in let _r5: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r5, "text", "Settings"); _ = ssWidgetProp(_r5, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.showSettings) }); return _r5 }()); return _r2 }()); _ = ssWidgetSetChild(_r1, 1, { () -> Any? in let _r6: Any? = TalkDSLWidget("VerticalStack"); _ = ssWidgetProp(_r6, "spacing", 14); _ = ssWidgetProp(_r6, "padding", 20); _ = ssWidgetAdd(_r6, { () -> Any? in let _r7: Any? = TalkDSLWidget("Button"); _ = ssWidgetProp(_r7, "text", "Open menu"); _ = ssWidgetProp(_r7, "onTap", { () -> Any? in return ssCallBlock(dispatch, Msg.toggleMenu) }); return _r7 }()); _ = ssWidgetAdd(_r6, { () -> Any? in let _r8: Any? = TalkDSLWidget("Label"); _ = ssWidgetProp(_r8, "text", ssConcat("Page: ", ssAsString(ssAt(model, TalkDSLSymbol("page"))))); _ = ssWidgetProp(_r8, "fontSize", 22); _ = ssWidgetFlag(_r8, "bold"); return _r8 }()); return _r6 }()); return _r1 }()
    }
}

