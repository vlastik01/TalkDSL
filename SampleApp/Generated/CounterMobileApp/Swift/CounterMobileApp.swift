import Foundation
#if canImport(SwiftUI)
import SwiftUI
#endif
#if canImport(UIKit)
import UIKit
#endif
#if canImport(SwiftCryptoKitWrapper)
import SwiftCryptoKitWrapper
#endif

// MARK: - SmallSharp Swift Runtime

public struct SmallSharpSymbol: Hashable, CustomStringConvertible {
    public let name: String
    public init(_ name: String) { self.name = name }
    public var description: String { "#\(name)" }
}

open class SmallSharpObject: NSObject {
    public override init() { super.init() }
    open func yourself() -> Any? { return self }
}

open class SmallSharpMVUApp: SmallSharpObject, ObservableObject {
    public override init() { super.init() }
    open func initModel() -> Any? { return ssDict([]) }
    open func update(_ msg: Any?, model: Any?) -> Any? { return model }
    open func view(_ model: Any?, dispatch: Any?) -> Any? { return SmallSharpWidget("VerticalStack") }
    open func subscriptions(_ model: Any?) -> Any? { return SmallSharpSub.none }
}

public final class SmallSharpWidget: CustomStringConvertible {
    public let kind: String
    public var props: [String: Any?] = [:]
    public var children: [SmallSharpWidget] = []

    public init(_ kind: String) { self.kind = kind }

    public var description: String {
        "a \(kind)(children: \(children.count))"
    }
}

public func ssWidgetProp(_ target: Any?, _ key: String, _ value: Any?) -> Any? {
    if let w = target as? SmallSharpWidget {
        w.props[key] = value
        return w
    }
    return target
}

public func ssWidgetFlag(_ target: Any?, _ flag: String) -> Any? {
    if let w = target as? SmallSharpWidget {
        w.props[flag] = true
        return w
    }
    return target
}

public func ssWidgetAdd(_ target: Any?, _ child: Any?) -> Any? {
    if let w = target as? SmallSharpWidget, let c = child as? SmallSharpWidget {
        w.children.append(c)
        return w
    }
    return target
}

public func ssWidgetSetChild(_ target: Any?, _ index: Int, _ child: Any?) -> Any? {
    if let w = target as? SmallSharpWidget, let c = child as? SmallSharpWidget {
        while w.children.count <= index {
            w.children.append(SmallSharpWidget(""))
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
    if let sym = key as? SmallSharpSymbol { return sym.name }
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

public func ssBool(_ value: Any?) -> Bool {
    if let b = value as? Bool { return b }
    return false
}

public func ssAsString(_ value: Any?) -> String {
    guard let v = value else { return "nil" }
    if let s = v as? String { return s }
    if let sym = v as? SmallSharpSymbol { return sym.description }
    if let i = v as? Int { return String(i) }
    if let d = v as? Double { return String(d) }
    if let b = v as? Bool { return b ? "true" : "false" }
    return String(describing: v)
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

public func ssEq(_ lhs: Any?, _ rhs: Any?) -> Bool {
    if lhs == nil && rhs == nil { return true }
    if let a = lhs as? SmallSharpOption, let b = rhs as? SmallSharpOption {
        if a.isSome != b.isSome { return false }
        return !a.isSome || ssEq(a.value, b.value)
    }
    if let a = lhs as? SmallSharpResult, let b = rhs as? SmallSharpResult {
        if a.isOk != b.isOk { return false }
        return a.isOk ? ssEq(a.value, b.value) : ssEq(a.error, b.error)
    }
    if let a = lhs as? SmallSharpSymbol, let b = rhs as? SmallSharpSymbol { return a == b }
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
    if let opt = block as? SmallSharpOption { return opt.isSome ? opt.value : nil }
    if let res = block as? SmallSharpResult { return res.isOk ? res.value : nil }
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
    if let opt = subject as? SmallSharpOption {
        let tag = opt.isSome ? "some" : "none"
        for (pattern, branch) in cases {
            if let sym = pattern as? SmallSharpSymbol, sym.name == tag {
                return opt.isSome ? ssCallBlock(branch, opt.value) : ssCallBlock(branch)
            }
        }
    } else if let res = subject as? SmallSharpResult {
        let tag = res.isOk ? "ok" : "error"
        for (pattern, branch) in cases {
            if let sym = pattern as? SmallSharpSymbol, sym.name == tag {
                return res.isOk ? ssCallBlock(branch, res.value) : ssCallBlock(branch, res.error)
            }
        }
    }
    var wildcard: Any? = nil
    for (pattern, branch) in cases {
        if let sym = pattern as? SmallSharpSymbol, sym.name == "_" {
            wildcard = branch
            continue
        }
        if ssEq(subject, pattern) {
            return ssCallBlock(branch, subject)
        }
    }
    return wildcard != nil ? ssCallBlock(wildcard, subject) : nil
}

// MARK: - SmallSharp F#-Style Monads & Computation Expressions

public final class SmallSharpOption: CustomStringConvertible {
    public let isSome: Bool
    public let value: Any?
    public static let none = SmallSharpOption(isSome: false, value: nil)
    private init(isSome: Bool, value: Any?) { self.isSome = isSome; self.value = value }
    public static func some(_ value: Any?) -> SmallSharpOption { SmallSharpOption(isSome: true, value: value) }
    public static func ofNullable(_ value: Any?) -> SmallSharpOption { value == nil ? .none : .some(value) }
    public var description: String { isSome ? "Some(\(ssAsString(value)))" : "None" }
}

public final class SmallSharpResult: CustomStringConvertible {
    public let isOk: Bool
    public let value: Any?
    public let error: Any?
    private init(isOk: Bool, value: Any?, error: Any?) { self.isOk = isOk; self.value = value; self.error = error }
    public static func ok(_ value: Any?) -> SmallSharpResult { SmallSharpResult(isOk: true, value: value, error: nil) }
    public static func error(_ err: Any?) -> SmallSharpResult { SmallSharpResult(isOk: false, value: nil, error: err) }
    public var description: String { isOk ? "Ok(\(ssAsString(value)))" : "Error(\(ssAsString(error)))" }
}

open class ComputationBuilder: SmallSharpObject {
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
        return opt.isSome ? ssCallBlock(fn, opt.value) : SmallSharpOption.none
    }
    open override func `return`(_ value: Any?) -> Any? { return SmallSharpOption.some(value) }
    open override func returnFrom(_ m: Any?) -> Any? { return ssCoerceOption(m) }
    open override func zero() -> Any? { return SmallSharpOption.none }
    open override func combine(_ first: Any?, with secondBlock: Any?) -> Any? {
        let opt = ssCoerceOption(first)
        return opt.isSome ? opt : ssCallBlock(secondBlock)
    }
    open override func merge(_ first: Any?, with second: Any?, `do` fn: Any?) -> Any? {
        let o1 = ssCoerceOption(first)
        let o2 = ssCoerceOption(second)
        return (o1.isSome && o2.isSome) ? ssCallBlock(fn, o1.value, o2.value) : SmallSharpOption.none
    }
    open override func `for`(_ collection: Any?, `do` bodyBlock: Any?) -> Any? {
        var last: Any? = SmallSharpOption.some(nil)
        for item in ssCoerceList(collection) {
            let step = ssCallBlock(bodyBlock, item)
            if let o = step as? SmallSharpOption, !o.isSome { return SmallSharpOption.none }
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
    open override func `return`(_ value: Any?) -> Any? { return SmallSharpResult.ok(value) }
    open override func returnFrom(_ m: Any?) -> Any? { return ssCoerceResult(m) }
    open override func zero() -> Any? { return SmallSharpResult.ok(nil) }
    open override func combine(_ first: Any?, with secondBlock: Any?) -> Any? {
        if let r = first as? SmallSharpResult, !r.isOk { return r }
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
        var last: Any? = SmallSharpResult.ok(nil)
        for item in ssCoerceList(collection) {
            let step = ssCallBlock(bodyBlock, item)
            if let r = step as? SmallSharpResult, !r.isOk { return r }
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

public func ssCoerceOption(_ value: Any?) -> SmallSharpOption {
    if let o = value as? SmallSharpOption { return o }
    return value == nil ? .none : .some(value)
}

public func ssCoerceResult(_ value: Any?) -> SmallSharpResult {
    if let r = value as? SmallSharpResult { return r }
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

public func ssIsSome(_ x: Any?) -> Bool { (x as? SmallSharpOption)?.isSome ?? false }
public func ssIsNone(_ x: Any?) -> Bool { (x as? SmallSharpOption).map { !$0.isSome } ?? (x == nil) }
public func ssIsOk(_ x: Any?) -> Bool { (x as? SmallSharpResult)?.isOk ?? false }
public func ssIsError(_ x: Any?) -> Bool { (x as? SmallSharpResult).map { !$0.isOk } ?? false }
public func ssErrorValue(_ x: Any?) -> Any? { (x as? SmallSharpResult)?.error }

public func ssDefaultValue(_ x: Any?, _ fallback: Any?) -> Any? {
    if let o = x as? SmallSharpOption { return o.isSome ? o.value : fallback }
    if let r = x as? SmallSharpResult { return r.isOk ? r.value : fallback }
    return x ?? fallback
}

public func ssDefaultWith(_ x: Any?, _ fn: Any?) -> Any? {
    if let o = x as? SmallSharpOption { return o.isSome ? o.value : ssCallBlock(fn) }
    if let r = x as? SmallSharpResult { return r.isOk ? r.value : ssCallBlock(fn, r.error) }
    return x ?? ssCallBlock(fn)
}

public func ssMap(_ x: Any?, _ fn: Any?) -> Any? {
    if let o = x as? SmallSharpOption { return o.isSome ? SmallSharpOption.some(ssCallBlock(fn, o.value)) : SmallSharpOption.none }
    if let r = x as? SmallSharpResult { return r.isOk ? SmallSharpResult.ok(ssCallBlock(fn, r.value)) : r }
    if let arr = x as? [Any?] { return arr.map { ssCallBlock(fn, $0) } }
    return x
}

public func ssMapError(_ x: Any?, _ fn: Any?) -> Any? {
    if let r = x as? SmallSharpResult { return r.isOk ? r : SmallSharpResult.error(ssCallBlock(fn, r.error)) }
    return x
}

public func ssBind(_ x: Any?, _ fn: Any?) -> Any? {
    if let o = x as? SmallSharpOption { return o.isSome ? ssCoerceOption(ssCallBlock(fn, o.value)) : SmallSharpOption.none }
    if let r = x as? SmallSharpResult { return r.isOk ? ssCoerceResult(ssCallBlock(fn, r.value)) : r }
    if let arr = x as? [Any?] { return ssFlatMap(arr, fn) }
    return x
}

public func ssFilter(_ x: Any?, _ fn: Any?) -> Any? {
    if let o = x as? SmallSharpOption { return (o.isSome && ssBool(ssCallBlock(fn, o.value))) ? o : SmallSharpOption.none }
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

public struct SmallSharpTaskError: Error, CustomStringConvertible, @unchecked Sendable {
    public let errorValue: Any?
    public init(_ errorValue: Any?) { self.errorValue = errorValue }
    public var description: String { ssAsString(errorValue) }
}

public final class SmallSharpTask: @unchecked Sendable, CustomStringConvertible {
    public let handle: _Concurrency.Task<Any?, Error>

    public init(_ handle: _Concurrency.Task<Any?, Error>) {
        self.handle = handle
    }

    public static func resolved(_ value: Any?) -> SmallSharpTask {
        return SmallSharpTask(_Concurrency.Task { return value })
    }

    public static func rejected(_ error: Any?) -> SmallSharpTask {
        return SmallSharpTask(_Concurrency.Task { throw SmallSharpTaskError(error) })
    }

    public static func delay(_ ms: Any?) -> SmallSharpTask {
        let millis = max(0, ssInt(ms))
        return SmallSharpTask(_Concurrency.Task.detached {
            try await _Concurrency.Task.sleep(nanoseconds: UInt64(millis) * 1_000_000)
            return nil
        })
    }

    public static func run(_ block: Any?) -> SmallSharpTask {
        return SmallSharpTask(_Concurrency.Task.detached {
            try _Concurrency.Task.checkCancellation()
            return ssCallBlock(block)
        })
    }

    public static func all(_ items: Any?) -> SmallSharpTask {
        let list = ssCoerceList(items)
        return SmallSharpTask(_Concurrency.Task.detached {
            var results: [Any?] = []
            for item in list {
                try _Concurrency.Task.checkCancellation()
                if let t = item as? SmallSharpTask {
                    results.append(try await t.handle.value)
                } else {
                    results.append(item)
                }
            }
            return results
        })
    }

    public func then(_ block: Any?) -> SmallSharpTask {
        let parent = self.handle
        return SmallSharpTask(_Concurrency.Task.detached {
            let val = try await parent.value
            try _Concurrency.Task.checkCancellation()
            let next = ssCallBlock(block, val)
            if let nested = next as? SmallSharpTask {
                return try await nested.handle.value
            }
            return next
        })
    }

    public func catchError(_ errorBlock: Any?) -> SmallSharpTask {
        let parent = self.handle
        return SmallSharpTask(_Concurrency.Task.detached {
            do {
                return try await parent.value
            } catch is CancellationError {
                throw CancellationError()
            } catch {
                try _Concurrency.Task.checkCancellation()
                let errVal = SmallSharpTask.unwrapError(error)
                let recovered = ssCallBlock(errorBlock, errVal)
                if let nested = recovered as? SmallSharpTask {
                    return try await nested.handle.value
                }
                return recovered
            }
        })
    }

    public func finally(_ cleanupBlock: Any?) -> SmallSharpTask {
        let parent = self.handle
        return SmallSharpTask(_Concurrency.Task.detached {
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
        if let ste = error as? SmallSharpTaskError {
            return ste.errorValue ?? ste.description
        }
        return error.localizedDescription
    }

    public var description: String { "a Task" }
}

public enum SmallSharpHttp {
    public static func get(_ urlObj: Any?) -> SmallSharpTask {
        let urlStr = ssAsString(urlObj)
        return SmallSharpTask(_Concurrency.Task.detached {
            guard let url = URL(string: urlStr) else {
                throw SmallSharpTaskError("Invalid URL: \(urlStr)")
            }
            let (data, response) = try await URLSession.shared.data(from: url)
            if let http = response as? HTTPURLResponse, http.statusCode >= 400 {
                throw SmallSharpTaskError("HTTP \(http.statusCode) (\(urlStr))")
            }
            return String(data: data, encoding: .utf8) ?? ""
        })
    }
}

public indirect enum SmallSharpCmd: @unchecked Sendable, CustomStringConvertible {
    case none
    case ofMsg(Any?)
    case delay(ms: Int, key: String?, msg: Any?)
    case batch([SmallSharpCmd])
    case cancel(String)
    case animate(String)
    case runTask(task: SmallSharpTask, key: String?, onSuccess: Any?, onError: Any?)
    case runBlock(work: Any?, key: String?, onSuccess: Any?, onError: Any?)

    public static func fromDelay(_ ms: Any?, key: Any? = nil, msg: Any?) -> SmallSharpCmd {
        let k: String? = key == nil ? nil : ssKeyString(key)
        return .delay(ms: max(0, ssInt(ms)), key: k, msg: msg)
    }

    public static func fromRun(_ work: Any?, key: Any? = nil, onSuccess: Any?, onError: Any?) -> SmallSharpCmd {
        let k: String? = key == nil ? nil : ssKeyString(key)
        return .runBlock(work: work, key: k, onSuccess: onSuccess, onError: onError)
    }

    public static func fromBatch(_ items: Any?) -> SmallSharpCmd {
        let cmds = ssCoerceList(items).compactMap { $0 as? SmallSharpCmd }
        return cmds.isEmpty ? .none : .batch(cmds)
    }

    public static func fromCancel(_ key: Any?) -> SmallSharpCmd {
        return .cancel(ssKeyString(key))
    }

    public static func fromAnimate(_ key: Any?) -> SmallSharpCmd {
        return .animate(ssKeyString(key))
    }

    public var description: String {
        switch self {
        case .none: return "Cmd none"
        case .ofMsg(let m): return "Cmd ofMsg: \(ssAsString(m))"
        case .delay(let ms, _, _): return "Cmd delay: \(ms)"
        case .batch(let c): return "Cmd batch: (\(c.count))"
        case .cancel(let k): return "Cmd cancel: #\(k)"
        case .animate(let k): return "Cmd animate: #\(k)"
        case .runTask(_, let k, _, _): return k == nil ? "Cmd task" : "Cmd task(#\(k!))"
        case .runBlock(_, let k, _, _): return k == nil ? "Cmd run" : "Cmd run(#\(k!))"
        }
    }
}

public indirect enum SmallSharpSub: @unchecked Sendable, CustomStringConvertible {
    case none
    case batch([SmallSharpSub])
    case every(key: String, ms: Int, msg: Any?)

    public static func fromBatch(_ items: Any?) -> SmallSharpSub {
        let subs = ssCoerceList(items).compactMap { $0 as? SmallSharpSub }
        return subs.isEmpty ? .none : .batch(subs)
    }

    public static func fromEvery(_ key: Any?, ms: Any?, msg: Any?) -> SmallSharpSub {
        let rawKey = ssKeyString(key)
        let k = rawKey.isEmpty ? "__sub_every" : rawKey
        return .every(key: k, ms: max(10, ssInt(ms)), msg: msg)
    }

    public func flattenByKey() -> [String: (ms: Int, msg: Any?)] {
        var acc: [String: (ms: Int, msg: Any?)] = [:]
        func collect(_ s: SmallSharpSub) {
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

public struct SmallSharpTransition: @unchecked Sendable {
    public let model: Any?
    public let cmd: SmallSharpCmd

    public init(_ model: Any?, _ cmd: SmallSharpCmd) {
        self.model = model
        self.cmd = cmd
    }

    public static func unwrap(_ value: Any?) -> (Any?, SmallSharpCmd) {
        if let t = value as? SmallSharpTransition {
            return (t.model, t.cmd)
        }
        return (value, .none)
    }
}

public func ssWithCmd(_ model: Any?, _ cmd: Any?) -> SmallSharpTransition {
    return SmallSharpTransition(model, (cmd as? SmallSharpCmd) ?? .none)
}

public func ssTaskThen(_ task: Any?, _ fn: Any?) -> SmallSharpTask {
    let t = (task as? SmallSharpTask) ?? SmallSharpTask.resolved(task)
    return t.then(fn)
}

public func ssTaskCatch(_ task: Any?, _ fn: Any?) -> SmallSharpTask {
    let t = (task as? SmallSharpTask) ?? SmallSharpTask.resolved(task)
    return t.catchError(fn)
}

public func ssTaskFinally(_ task: Any?, _ fn: Any?) -> SmallSharpTask {
    let t = (task as? SmallSharpTask) ?? SmallSharpTask.resolved(task)
    return t.finally(fn)
}

@discardableResult
public func ssTaskCancel(_ task: Any?) -> Any? {
    if let t = task as? SmallSharpTask { t.cancel() }
    return task
}

public func ssTaskAwait(_ task: Any?) -> Any? {
    if let t = task as? SmallSharpTask { return t.awaitValue() }
    return task
}

public func ssTaskToCmd(_ task: Any?, _ key: Any?, _ onSuccess: Any?, _ onError: Any?) -> SmallSharpCmd {
    let t = (task as? SmallSharpTask) ?? SmallSharpTask.resolved(task)
    let keyStr: String? = key == nil ? nil : ssKeyString(key)
    return .runTask(task: t, key: keyStr, onSuccess: onSuccess, onError: onError)
}

#if canImport(SwiftUI)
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

    var body: some View {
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

public func ssColor(_ value: Any?) -> Color? {
    guard let v = value else { return nil }
    let raw = ((v as? SmallSharpSymbol)?.name ?? ssAsString(v)).trimmingCharacters(in: .whitespacesAndNewlines)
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
private struct FocusBorderTextField: View {
    let placeholder: String
    @Binding var text: String
    let idleBorder: Color?
    let focusBorder: Color?
    let onSubmit: () -> Void
    @FocusState private var focused: Bool

    private var activeBorder: Color? {
        focused ? (focusBorder ?? idleBorder) : idleBorder
    }

    private var lineWidth: CGFloat {
        guard activeBorder != nil else { return 0 }
        return (focused && focusBorder != nil) ? 3 : 2
    }

    var body: some View {
        SwiftUI.TextField(placeholder, text: $text)
            .textFieldStyle(.roundedBorder)
            .focused($focused)
            .onSubmit(onSubmit)
            .overlay(
                RoundedRectangle(cornerRadius: 6)
                    .stroke(activeBorder ?? Color.clear, lineWidth: lineWidth)
            )
    }
}

public struct SmallSharpWidgetView: View {
    public let node: SmallSharpWidget
    public init(_ node: SmallSharpWidget) { self.node = node }
    public var body: some View { renderNode(node) }

    private func renderNode(_ node: SmallSharpWidget) -> AnyView {
        let base: AnyView
        switch node.kind {
        case "VerticalStack", "Card":
            let spacing = CGFloat(ssDouble(node.props["spacing"] ?? 8))
            base = AnyView(VStack(spacing: spacing) {
                ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                    renderNode(child)
                }
            })
        case "HorizontalStack", "ResponsiveStack":
            let spacing = CGFloat(ssDouble(node.props["spacing"] ?? 8))
            base = AnyView(HStack(spacing: spacing) {
                ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                    renderNode(child)
                }
            })
        case "ScrollView":
            base = AnyView(SwiftUI.ScrollView {
                VStack(spacing: CGFloat(ssDouble(node.props["spacing"] ?? 8))) {
                    ForEach(Array(node.children.enumerated()), id: \.offset) { _, child in
                        renderNode(child)
                    }
                }
            })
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
            // MAUI / iOS label primary when color is omitted.
            let fg = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 28.0/255.0, green: 28.0/255.0, blue: 30.0/255.0)
            var txt = Text(text).font(.system(size: size, weight: weight)).foregroundColor(fg)
            if ssBool(node.props["italic"] ?? nil) { txt = txt.italic() }
            base = AnyView(txt)
        case "Button":
            let title = ssAsString(node.props["text"] ?? "Button")
            let onTap = node.props["onTap"] ?? nil
            // Mac Catalyst / default MAUI Button: system-blue text (not purple fill).
            let fg = ssColor((node.props["foregroundColor"] ?? nil) ?? (node.props["color"] ?? nil))
                ?? Color(red: 0, green: 122.0/255.0, blue: 1.0)
            base = AnyView(
                SwiftUI.Button(action: { _ = ssCallBlock(onTap) }) {
                    Text(title).frame(maxWidth: .infinity, alignment: .leading).foregroundColor(fg)
                }
                .buttonStyle(.plain)
            )
        case "TextField":
            let currentText = ssAsString(node.props["text"] ?? "")
            let placeholder = ssAsString(node.props["placeholder"] ?? "")
            let onChange = node.props["onChange"] ?? nil
            let onSubmit = node.props["onSubmit"] ?? nil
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
                onSubmit: { _ = ssCallBlock(onSubmit) }
            ))
        case "Switch":
            let currentOn = ssBool(node.props["isOn"] ?? nil)
            let label = ssAsString(node.props["text"] ?? "")
            let onChange = node.props["onChange"] ?? nil
            let binding = Binding<Bool>(
                get: { currentOn },
                set: { newVal in _ = ssCallBlock(onChange, newVal) }
            )
            base = AnyView(SwiftUI.Toggle(label, isOn: binding))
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
        if let pad = node.props["padding"] ?? nil {
            styled = AnyView(styled.padding(CGFloat(ssDouble(pad))))
        } else if isButton {
            styled = AnyView(styled.padding(EdgeInsets(top: 6, leading: 8, bottom: 6, trailing: 8)))
        }
        if let bg = ssColor(node.props["backgroundColor"] ?? nil) {
            styled = AnyView(styled.background(bg))
        } else if isButton {
            styled = AnyView(styled.background(Color.clear))
        }
        if let radius = node.props["cornerRadius"] ?? nil {
            styled = AnyView(styled.cornerRadius(CGFloat(ssDouble(radius))))
        }
        if let opacity = node.props["opacity"] ?? nil {
            styled = AnyView(styled.opacity(ssDouble(opacity)))
        }
        return styled
    }
}

@MainActor
public final class SmallSharpMVUStore: ObservableObject {
    private struct ActiveSubEntry {
        let ms: Int
        let msgSig: String
        let task: _Concurrency.Task<Void, Never>
    }

    public let app: SmallSharpMVUApp
    @Published public private(set) var model: Any?
    private var activeCmds: [String: _Concurrency.Task<Void, Never>] = [:]
    private var activeSubs: [String: ActiveSubEntry] = [:]
    private var isDisposed = false

    public init(app: SmallSharpMVUApp) {
        self.app = app
        let (initModel, initCmd) = SmallSharpTransition.unwrap(app.initModel())
        self.model = initModel
        reconcileSubscriptions(app.subscriptions(initModel))
        execute(initCmd)
    }

    public func dispatch(_ msg: Any?) {
        guard !isDisposed else { return }
        let (nextModel, nextCmd) = SmallSharpTransition.unwrap(app.update(msg, model: model))
        self.model = nextModel
        reconcileSubscriptions(app.subscriptions(nextModel))
        execute(nextCmd)
    }

    public func reconcileSubscriptions(_ rawSub: Any?) {
        guard !isDisposed else { return }
        let sub = (rawSub as? SmallSharpSub) ?? .none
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

    public func execute(_ cmd: SmallSharpCmd) {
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
        case .animate:
            // Host chrome; no-op unless platform wires animationKey playback.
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
                    if onError != nil, let errMsg = ssCallBlock(onError, SmallSharpTask.unwrapError(error)) {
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

public struct SmallSharpMVUHostView: View {
    @StateObject private var store: SmallSharpMVUStore

    public init(app: SmallSharpMVUApp) {
        self._store = StateObject(wrappedValue: SmallSharpMVUStore(app: app))
    }

    public var body: some View {
        let dispatch: (Any?) -> Any? = { msg in
            store.dispatch(msg)
            return nil
        }
        Group {
            if let widget = store.app.view(store.model, dispatch: dispatch) as? SmallSharpWidget {
                SmallSharpWidgetView(widget)
            } else {
                Text("SmallSharp App")
            }
        }
        .onDisappear {
            store.cancelAll()
        }
    }
}
#endif

open class CounterApp: SmallSharpMVUApp {

    open override func initModel() -> Any? {
        return ssDict([(SmallSharpSymbol("count"), 0), (SmallSharpSymbol("step"), 1)])
    }

    open override func update(_ msg: Any?, model: Any?) -> Any? {
        var count: Any? = nil
        var step: Any? = nil
        count = ssAt(model, SmallSharpSymbol("count"))
        step = ssAt(model, SmallSharpSymbol("step"))
        if ssBool(ssEq(msg, SmallSharpSymbol("increment"))) {
            return ssAtPutImmutable(model, SmallSharpSymbol("count"), ssAdd(count, step))
        }
        if ssBool(ssEq(msg, SmallSharpSymbol("decrement"))) {
            return ssAtPutImmutable(model, SmallSharpSymbol("count"), ssSub(count, step))
        }
        return model
    }

    open override func view(_ model: Any?, dispatch: Any?) -> Any? {
        return { () -> Any? in let _r1: Any? = SmallSharpWidget("VerticalStack"); _ = ssWidgetProp(_r1, "text", ssAsString(ssAt(model, SmallSharpSymbol("count")))); _ = ssWidgetProp(_r1, "spacing", 16); _ = ssWidgetProp(_r1, "padding", 24); _ = ssWidgetProp(_r1, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("decrement")) }); _ = ssWidgetAdd(_r1, { () -> Any? in let _r2: Any? = SmallSharpWidget("Label"); _ = ssWidgetProp(_r2, "text", ssConcat("Count: ", ssAsString(ssAt(model, SmallSharpSymbol("count"))))); _ = ssWidgetProp(_r2, "fontSize", 28); _ = ssWidgetFlag(_r2, "bold"); return _r2 }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r3: Any? = SmallSharpWidget("HorizontalStack"); _ = ssWidgetProp(_r3, "spacing", 20); _ = ssWidgetAdd(_r3, { () -> Any? in let _r4: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r4, "text", "-"); _ = ssWidgetProp(_r4, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("decrement")) }); return _r4 }()); _ = ssWidgetAdd(_r3, { () -> Any? in let _r5: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r5, "text", "+"); _ = ssWidgetProp(_r5, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("increment")) }); return _r5 }()); return _r3 }()); return _r1 }()
    }
}

open class TodoApp: SmallSharpMVUApp {

    open override func initModel() -> Any? {
        return ssDict([(SmallSharpSymbol("items"), [Any?](["Design SmallSharp AST", "Extract Native Project", "Ship Zero-Bridge App"]))])
    }

    open override func update(_ msg: Any?, model: Any?) -> Any? {
        var items: Any? = nil
        items = ssAt(model, SmallSharpSymbol("items"))
        return ssMatch(msg, [(SmallSharpSymbol("addSample"), { () -> Any? in return ssAtPutImmutable(model, SmallSharpSymbol("items"), ssAddImmutable(items, "New Task Item")) }), (SmallSharpSymbol("removeLast"), { () -> Any? in return ssAtPutImmutable(model, SmallSharpSymbol("items"), ssRemoveAtImmutable(items, ssSize(items))) }), (SmallSharpSymbol("_"), { () -> Any? in return model })])
    }

    open override func view(_ model: Any?, dispatch: Any?) -> Any? {
        return { () -> Any? in let _r1: Any? = SmallSharpWidget("VerticalStack"); _ = ssWidgetProp(_r1, "spacing", 14); _ = ssWidgetProp(_r1, "padding", 20); _ = ssWidgetAdd(_r1, { () -> Any? in let _r2: Any? = SmallSharpWidget("Label"); _ = ssWidgetProp(_r2, "text", "SmallSharp Todo List"); _ = ssWidgetProp(_r2, "fontSize", 24); return ssWidgetFlag(_r2, "bold") }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r3: Any? = SmallSharpWidget("HorizontalStack"); _ = ssWidgetProp(_r3, "spacing", 10); _ = ssWidgetAdd(_r3, { () -> Any? in let _r4: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r4, "text", "+ Add Task"); return ssWidgetProp(_r4, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("addSample")) }) }()); _ = ssWidgetAdd(_r3, { () -> Any? in let _r5: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r5, "text", "Remove Last"); return ssWidgetProp(_r5, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("removeLast")) }) }()); return _r3 }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r6: Any? = SmallSharpWidget("ListView"); _ = ssWidgetProp(_r6, "items", ssAt(model, SmallSharpSymbol("items"))); return ssWidgetProp(_r6, "spacing", 8) }()); return _r1 }()
    }
}

open class CheckoutService: SmallSharpObject {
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
        return { () -> Any? in let _r1: Any? = super.view(model, dispatch: dispatch); _ = ssWidgetProp(_r1, "backgroundColor", SmallSharpSymbol("blue")); return _r1 }()
    }
}

open class AsyncDemoApp: SmallSharpMVUApp {

    open override func initModel() -> Any? {
        return ssDict([(SmallSharpSymbol("status"), "Idle"), (SmallSharpSymbol("ticks"), 0), (SmallSharpSymbol("response"), "Click Start Timer or Fetch HTTP")])
    }

    open override func update(_ msg: Any?, model: Any?) -> Any? {
        var rawType: Any? = nil
        var msgType: Any? = nil
        rawType = ssAt(msg, SmallSharpSymbol("type"))
        msgType = (ssBool(ssEq(rawType, nil)) ? ssCallBlock({ () -> Any? in return msg }) : ssCallBlock({ () -> Any? in return rawType }))
        return ssMatch(msgType, [(SmallSharpSymbol("startTimer"), { () -> Any? in return ssWithCmd(ssAtPutImmutable(model, SmallSharpSymbol("status"), "Timer running (800ms)..."), SmallSharpCmd.fromDelay(800, key: SmallSharpSymbol("timer"), msg: SmallSharpSymbol("timerDone"))) }), (SmallSharpSymbol("timerDone"), { () -> Any? in return ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("status"), "Timer completed"), SmallSharpSymbol("ticks"), ssAdd(ssAt(model, SmallSharpSymbol("ticks")), 1)) }), (SmallSharpSymbol("fetchHttp"), { () -> Any? in return ssWithCmd(ssAtPutImmutable(model, SmallSharpSymbol("status"), "Fetching https://httpbin.org/uuid ..."), ssTaskToCmd(SmallSharpHttp.get("https://httpbin.org/uuid"), SmallSharpSymbol("fetchHttp"), { (body: Any?) -> Any? in return ssDict([(SmallSharpSymbol("type"), SmallSharpSymbol("httpLoaded")), (SmallSharpSymbol("payload"), body)]) }, { (err: Any?) -> Any? in return ssDict([(SmallSharpSymbol("type"), SmallSharpSymbol("httpFailed")), (SmallSharpSymbol("error"), err)]) })) }), (SmallSharpSymbol("httpLoaded"), { () -> Any? in return ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("status"), "HTTP Loaded"), SmallSharpSymbol("response"), ssAt(msg, SmallSharpSymbol("payload"))) }), (SmallSharpSymbol("httpFailed"), { () -> Any? in return ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("status"), "HTTP Error"), SmallSharpSymbol("response"), ssAt(msg, SmallSharpSymbol("error"))) }), (SmallSharpSymbol("cancelAll"), { () -> Any? in return ssWithCmd(ssAtPutImmutable(model, SmallSharpSymbol("status"), "Cancelled in-flight commands"), SmallSharpCmd.fromBatch([Any?]([SmallSharpCmd.fromCancel(SmallSharpSymbol("timer")), SmallSharpCmd.fromCancel(SmallSharpSymbol("fetchHttp"))]))) }), (SmallSharpSymbol("_"), { () -> Any? in return model })])
    }

    open override func view(_ model: Any?, dispatch: Any?) -> Any? {
        return { () -> Any? in let _r1: Any? = SmallSharpWidget("VerticalStack"); _ = ssWidgetProp(_r1, "spacing", 14); _ = ssWidgetProp(_r1, "padding", 20); _ = ssWidgetAdd(_r1, { () -> Any? in let _r2: Any? = SmallSharpWidget("Label"); _ = ssWidgetProp(_r2, "text", "SmallSharp Async MVU Demo"); _ = ssWidgetProp(_r2, "fontSize", 24); return ssWidgetFlag(_r2, "bold") }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r3: Any? = SmallSharpWidget("Label"); _ = ssWidgetProp(_r3, "text", ssConcat("Status: ", ssAsString(ssAt(model, SmallSharpSymbol("status"))))); return ssWidgetProp(_r3, "fontSize", 16) }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r4: Any? = SmallSharpWidget("Label"); _ = ssWidgetProp(_r4, "text", ssConcat("Completed Timers: ", ssAsString(ssAt(model, SmallSharpSymbol("ticks"))))); return ssWidgetProp(_r4, "fontSize", 16) }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r5: Any? = SmallSharpWidget("Label"); _ = ssWidgetProp(_r5, "text", ssConcat("Response: ", ssAsString(ssAt(model, SmallSharpSymbol("response"))))); return ssWidgetProp(_r5, "fontSize", 14) }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r6: Any? = SmallSharpWidget("HorizontalStack"); _ = ssWidgetProp(_r6, "spacing", 10); _ = ssWidgetAdd(_r6, { () -> Any? in let _r7: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r7, "text", "Start Timer (800ms)"); return ssWidgetProp(_r7, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("startTimer")) }) }()); _ = ssWidgetAdd(_r6, { () -> Any? in let _r8: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r8, "text", "Fetch HTTP"); return ssWidgetProp(_r8, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("fetchHttp")) }) }()); _ = ssWidgetAdd(_r6, { () -> Any? in let _r9: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r9, "text", "Cancel Active"); return ssWidgetProp(_r9, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("cancelAll")) }) }()); return _r6 }()); return _r1 }()
    }
}

open class AsyncTimerApp: SmallSharpMVUApp {

    open override func initModel() -> Any? {
        return ssDict([(SmallSharpSymbol("running"), false), (SmallSharpSymbol("seconds"), 0), (SmallSharpSymbol("banner"), "Ready"), (SmallSharpSymbol("result"), "None")])
    }

    open override func subscriptions(_ model: Any?) -> Any? {
        if ssBool(ssAt(model, SmallSharpSymbol("running"))) {
            return SmallSharpSub.fromEvery(SmallSharpSymbol("clock"), ms: 1000, msg: SmallSharpSymbol("tick"))
        }
        return SmallSharpSub.none
    }

    open override func update(_ msg: Any?, model: Any?) -> Any? {
        var rawType: Any? = nil
        var msgType: Any? = nil
        rawType = ssAt(msg, SmallSharpSymbol("type"))
        msgType = (ssBool(ssEq(rawType, nil)) ? ssCallBlock({ () -> Any? in return msg }) : ssCallBlock({ () -> Any? in return rawType }))
        return ssMatch(msgType, [(SmallSharpSymbol("toggle"), { () -> Any? in var nextRunning: Any? = nil; nextRunning = (ssBool(ssAt(model, SmallSharpSymbol("running"))) ? ssCallBlock({ () -> Any? in return false }) : ssCallBlock({ () -> Any? in return true })); return ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("running"), nextRunning), SmallSharpSymbol("banner"), (ssBool(nextRunning) ? ssCallBlock({ () -> Any? in return "Timer running" }) : ssCallBlock({ () -> Any? in return "Timer paused" }))) }), (SmallSharpSymbol("tick"), { () -> Any? in return ssAtPutImmutable(model, SmallSharpSymbol("seconds"), ssAdd(ssAt(model, SmallSharpSymbol("seconds")), 1)) }), (SmallSharpSymbol("runJob"), { () -> Any? in return ssWithCmd(ssAtPutImmutable(model, SmallSharpSymbol("banner"), "Computing in background..."), SmallSharpCmd.fromRun({ () -> Any? in return ssMul(ssAdd(100, 25), 4) }, key: SmallSharpSymbol("compute"), onSuccess: { (val: Any?) -> Any? in return ssDict([(SmallSharpSymbol("type"), SmallSharpSymbol("jobDone")), (SmallSharpSymbol("value"), val)]) }, onError: { (err: Any?) -> Any? in return ssDict([(SmallSharpSymbol("type"), SmallSharpSymbol("jobFailed")), (SmallSharpSymbol("error"), err)]) })) }), (SmallSharpSymbol("jobDone"), { () -> Any? in return ssWithCmd(ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("result"), ssAsString(ssAt(msg, SmallSharpSymbol("value")))), SmallSharpSymbol("banner"), "Background job finished"), SmallSharpCmd.fromDelay(1200, msg: SmallSharpSymbol("clearBanner"))) }), (SmallSharpSymbol("jobFailed"), { () -> Any? in return ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("result"), ssAsString(ssAt(msg, SmallSharpSymbol("error")))), SmallSharpSymbol("banner"), "Background job failed") }), (SmallSharpSymbol("cancelJob"), { () -> Any? in return ssWithCmd(ssAtPutImmutable(model, SmallSharpSymbol("banner"), "Cancelled background job"), SmallSharpCmd.fromBatch([Any?]([SmallSharpCmd.fromCancel(SmallSharpSymbol("compute")), SmallSharpCmd.fromDelay(600, msg: SmallSharpSymbol("clearBanner"))]))) }), (SmallSharpSymbol("clearBanner"), { () -> Any? in return ssAtPutImmutable(model, SmallSharpSymbol("banner"), "Ready") }), (SmallSharpSymbol("_"), { () -> Any? in return model })])
    }

    open override func view(_ model: Any?, dispatch: Any?) -> Any? {
        return { () -> Any? in let _r1: Any? = SmallSharpWidget("VerticalStack"); _ = ssWidgetProp(_r1, "spacing", 14); _ = ssWidgetProp(_r1, "padding", 20); _ = ssWidgetAdd(_r1, { () -> Any? in let _r2: Any? = SmallSharpWidget("Label"); _ = ssWidgetProp(_r2, "text", "SmallSharp Multitasking (Cmd + Sub)"); _ = ssWidgetProp(_r2, "fontSize", 22); return ssWidgetFlag(_r2, "bold") }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r3: Any? = SmallSharpWidget("Label"); _ = ssWidgetProp(_r3, "text", ssConcat("Elapsed Seconds: ", ssAsString(ssAt(model, SmallSharpSymbol("seconds"))))); return ssWidgetProp(_r3, "fontSize", 18) }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r4: Any? = SmallSharpWidget("Label"); _ = ssWidgetProp(_r4, "text", ssConcat("Banner: ", ssAsString(ssAt(model, SmallSharpSymbol("banner"))))); return ssWidgetProp(_r4, "fontSize", 15) }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r5: Any? = SmallSharpWidget("Label"); _ = ssWidgetProp(_r5, "text", ssConcat("Last Job Result: ", ssAsString(ssAt(model, SmallSharpSymbol("result"))))); return ssWidgetProp(_r5, "fontSize", 15) }()); _ = ssWidgetAdd(_r1, { () -> Any? in let _r6: Any? = SmallSharpWidget("HorizontalStack"); _ = ssWidgetProp(_r6, "spacing", 10); _ = ssWidgetAdd(_r6, { () -> Any? in let _r7: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r7, "text", "Start / Pause Timer"); return ssWidgetProp(_r7, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("toggle")) }) }()); _ = ssWidgetAdd(_r6, { () -> Any? in let _r8: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r8, "text", "Run Background Job"); return ssWidgetProp(_r8, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("runJob")) }) }()); _ = ssWidgetAdd(_r6, { () -> Any? in let _r9: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r9, "text", "Cancel Job"); return ssWidgetProp(_r9, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("cancelJob")) }) }()); return _r6 }()); return _r1 }()
    }
}

open class FlyoutMenuApp: SmallSharpMVUApp {

    open override func initModel() -> Any? {
        return ssDict([(SmallSharpSymbol("menuOpen"), false), (SmallSharpSymbol("page"), "Home")])
    }

    open override func update(_ msg: Any?, model: Any?) -> Any? {
        return ssMatch(msg, [(SmallSharpSymbol("toggleMenu"), { () -> Any? in return ssAtPutImmutable(model, SmallSharpSymbol("menuOpen"), (ssBool(ssAt(model, SmallSharpSymbol("menuOpen"))) ? ssCallBlock({ () -> Any? in return false }) : ssCallBlock({ () -> Any? in return true }))) }), (SmallSharpSymbol("closeMenu"), { () -> Any? in return ssAtPutImmutable(model, SmallSharpSymbol("menuOpen"), false) }), (SmallSharpSymbol("showHome"), { () -> Any? in return ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("page"), "Home"), SmallSharpSymbol("menuOpen"), false) }), (SmallSharpSymbol("showSettings"), { () -> Any? in return ssAtPutImmutable(ssAtPutImmutable(model, SmallSharpSymbol("page"), "Settings"), SmallSharpSymbol("menuOpen"), false) }), (SmallSharpSymbol("_"), { () -> Any? in return model })])
    }

    open override func view(_ model: Any?, dispatch: Any?) -> Any? {
        return { () -> Any? in let _r1: Any? = SmallSharpWidget("Flyout"); _ = ssWidgetProp(_r1, "isOpen", ssAt(model, SmallSharpSymbol("menuOpen"))); _ = ssWidgetProp(_r1, "paneWidth", 250); _ = ssWidgetProp(_r1, "onDismiss", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("closeMenu")) }); _ = ssWidgetSetChild(_r1, 0, { () -> Any? in let _r2: Any? = SmallSharpWidget("VerticalStack"); _ = ssWidgetProp(_r2, "spacing", 12); _ = ssWidgetProp(_r2, "padding", 16); _ = ssWidgetProp(_r2, "backgroundColor", "#1E1E2E"); _ = ssWidgetAdd(_r2, { () -> Any? in let _r3: Any? = SmallSharpWidget("Label"); _ = ssWidgetProp(_r3, "text", "Menu"); _ = ssWidgetProp(_r3, "fontSize", 20); _ = ssWidgetFlag(_r3, "bold"); return _r3 }()); _ = ssWidgetAdd(_r2, { () -> Any? in let _r4: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r4, "text", "Home"); _ = ssWidgetProp(_r4, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("showHome")) }); return _r4 }()); _ = ssWidgetAdd(_r2, { () -> Any? in let _r5: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r5, "text", "Settings"); _ = ssWidgetProp(_r5, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("showSettings")) }); return _r5 }()); return _r2 }()); _ = ssWidgetSetChild(_r1, 1, { () -> Any? in let _r6: Any? = SmallSharpWidget("VerticalStack"); _ = ssWidgetProp(_r6, "spacing", 14); _ = ssWidgetProp(_r6, "padding", 20); _ = ssWidgetAdd(_r6, { () -> Any? in let _r7: Any? = SmallSharpWidget("Button"); _ = ssWidgetProp(_r7, "text", "Open menu"); _ = ssWidgetProp(_r7, "onTap", { () -> Any? in return ssCallBlock(dispatch, SmallSharpSymbol("toggleMenu")) }); return _r7 }()); _ = ssWidgetAdd(_r6, { () -> Any? in let _r8: Any? = SmallSharpWidget("Label"); _ = ssWidgetProp(_r8, "text", ssConcat("Page: ", ssAsString(ssAt(model, SmallSharpSymbol("page"))))); _ = ssWidgetProp(_r8, "fontSize", 22); _ = ssWidgetFlag(_r8, "bold"); return _r8 }()); return _r6 }()); return _r1 }()
    }
}

