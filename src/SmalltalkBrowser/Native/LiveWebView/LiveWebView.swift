import AppKit
import WebKit

// Live Avalonia WebView helper — WKWebView as an NSView for NativeControlHost.
// Exports:
//   TalkDSL_WebView_Create() -> retained WKWebView*
//   TalkDSL_WebView_Load(view, cString) — URL or HTML (<…>)
//   TalkDSL_WebView_Release(view)

@_cdecl("TalkDSL_WebView_Create")
public func TalkDSL_WebView_Create() -> UnsafeMutableRawPointer {
    let config = WKWebViewConfiguration()
    let wv = WKWebView(frame: NSRect(x: 0, y: 0, width: 100, height: 100), configuration: config)
    wv.autoresizingMask = [.width, .height]
    return Unmanaged.passRetained(wv).toOpaque()
}

@_cdecl("TalkDSL_WebView_Load")
public func TalkDSL_WebView_Load(_ view: UnsafeMutableRawPointer, _ text: UnsafePointer<CChar>?) {
    guard let text else { return }
    let wv = Unmanaged<WKWebView>.fromOpaque(view).takeUnretainedValue()
    let s = String(cString: text)
    let trimmed = s.trimmingCharacters(in: .whitespacesAndNewlines)
    if trimmed.isEmpty { return }
    if trimmed.lowercased().hasPrefix("<") {
        wv.loadHTMLString(s, baseURL: nil)
        return
    }
    guard let url = URL(string: trimmed) else { return }
    wv.load(URLRequest(url: url))
}

@_cdecl("TalkDSL_WebView_Release")
public func TalkDSL_WebView_Release(_ view: UnsafeMutableRawPointer) {
    Unmanaged<WKWebView>.fromOpaque(view).release()
}
