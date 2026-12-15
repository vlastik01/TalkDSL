# Migration gap — BlazorWebView

- **Category:** `Web`
- **Source:** MAUI `BlazorWebView` (`HostPage="wwwroot/index.html"`, `RootComponent`)
- **Message:** Host a Blazor Razor web app inside a native TalkDSL `WebView` via Blazor WebAssembly.
- **Status:** Resolved (`MauiBlazorWasmPublisher` compiles Razor + `wwwroot/` + pure-.NET services into `Assets/blazor/`, loaded via `WebView new source: 'asset://blazor/index.html'`).

## Implemented Smalltalk

```smalltalk
WebView new
  source: 'asset://blazor/index.html';
  yourself.
```

## Host / emitter notes

- **HOST_PARITY: WebViewLocalAssetWasm** — do **not** remigrate as placeholder labels or external docs URL.
- **Migrator (`MauiBlazorWasmPublisher`):** Copies `wwwroot/**`, `**/*.razor`, `**/*.razor.cs`, `**/*.razor.css`, and pure-.NET C# services/models (e.g. `WeatherForecastService`), rewrites `blazor.webview.js` → `blazor.webassembly.js`, publishes with `Microsoft.NET.Sdk.BlazorWebAssembly`, and writes the static bundle to `{App}-TalkDSL/Assets/blazor/`.
- **Android (`KotlinAndroidEmitter`):** Copies `Assets/blazor/**` to `app/src/main/assets/blazor/**` and intercepts `https://<bucket>.appassets.talkdsl.local/` in `WebViewClient.shouldInterceptRequest` with `application/wasm` MIME type and SPA fallback to `index.html`.
- **iOS (`SwiftEmitter` / `SwiftIosEmitter`):** Bundles `WebAssets/blazor/**` as a folder resource and serves `talkdsl-asset://<bucket>/<path>` via `WKURLSchemeHandler` (`SsAssetSchemeHandler`) with `application/wasm` MIME type and SPA fallback.
- **Live (macOS / Desktop):** Serves `Assets/<bucket>/` over loopback HTTP (`http://127.0.0.1:<port>/`) with `application/wasm` MIME type and SPA fallback so `WKWebView` boots Blazor WASM offline.
