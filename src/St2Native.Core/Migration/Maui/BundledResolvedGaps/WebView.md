# Migration gap — WebView

- **Category:** `Web`
- **Source:** MAUI `WebView` (`Source` URI / HTML)
- **Message:** Display a web page or HTML string in a native web engine.
- **Status:** Resolved (catalog `WebView` + Live WKWebView + Swift/Kotlin hosts).

## Implemented Smalltalk

```smalltalk
WebView new
  source: 'https://www.microsoft.com';
  yourself.
```

HTML content is also valid as `source:` when the string starts with `<`.

## Host / emitter notes

- **HOST_PARITY: WebViewSource** — do **not** remigrate as Card + Label stand-in.
- Live (macOS): `LiveWebViewControl` + `libTalkDSLWebView.dylib` (WKWebView).
- Swift: `SsWebView` (`WKWebView`).
- Kotlin: `android.webkit.WebView` + `loadUrl`.
- Desktop emitter: URL panel stand-in (same marker); Live is the full macOS host.
