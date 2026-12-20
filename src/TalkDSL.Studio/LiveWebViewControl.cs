using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;

namespace SmalltalkBrowser;

/// <summary>
/// HOST_PARITY: WebViewLocalAssetWasm — serves <c>Assets/&lt;bucket&gt;/</c> over loopback HTTP
/// (<c>http://127.0.0.1:&lt;port&gt;/</c>) with <c>application/wasm</c> MIME and SPA fallback so WKWebView
/// can boot Blazor WebAssembly bundles offline with <c>fetch()</c> and <c>WebAssembly.instantiateStreaming</c>.
/// </summary>
internal static class LocalWebAssetServer
{
    private sealed class BucketServer
    {
        public required string RootDir { get; init; }
        public required int Port { get; init; }
        public required HttpListener Listener { get; init; }
    }

    private static readonly ConcurrentDictionary<string, BucketServer> Servers = new(StringComparer.Ordinal);

    public static string? TryResolveAssetUrl(string? projectRoot, string source)
    {
        if (string.IsNullOrWhiteSpace(projectRoot)
            || !source.StartsWith("asset://", StringComparison.OrdinalIgnoreCase))
            return null;

        var rest = source["asset://".Length..].TrimStart('/');
        var slash = rest.IndexOf('/');
        var bucket = slash >= 0 ? rest[..slash] : rest;
        var relPath = slash >= 0 ? rest[(slash + 1)..] : "";
        if (string.IsNullOrWhiteSpace(bucket) || bucket.Contains("..", StringComparison.Ordinal))
            return null;
        if (relPath.Equals("index.html", StringComparison.OrdinalIgnoreCase))
            relPath = "";

        var rootDir = Path.GetFullPath(Path.Combine(projectRoot, "Assets", bucket));
        if (!Directory.Exists(rootDir))
            return null;

        var server = Servers.GetOrAdd(rootDir, StartServer);
        return $"http://127.0.0.1:{server.Port}/{relPath.TrimStart('/')}";
    }

    private static BucketServer StartServer(string rootDir)
    {
        var port = FindFreePort();
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();

        var server = new BucketServer { RootDir = rootDir, Port = port, Listener = listener };
        _ = Task.Run(() => ServeLoop(server));
        return server;
    }

    private static int FindFreePort()
    {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        return ((IPEndPoint)tcp.LocalEndpoint).Port;
    }

    private static async Task ServeLoop(BucketServer server)
    {
        while (server.Listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await server.Listener.GetContextAsync().ConfigureAwait(false);
            }
            catch
            {
                break;
            }

            _ = Task.Run(() => HandleRequest(server.RootDir, ctx));
        }
    }

    private static void HandleRequest(string rootDir, HttpListenerContext ctx)
    {
        try
        {
            var rawPath = Uri.UnescapeDataString(ctx.Request.Url?.AbsolutePath ?? "/").TrimStart('/');
            if (rawPath.Length == 0)
                rawPath = "index.html";

            var full = Path.GetFullPath(Path.Combine(rootDir, rawPath.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(rootDir, StringComparison.Ordinal))
            {
                ctx.Response.StatusCode = 403;
                ctx.Response.Close();
                return;
            }

            if (!File.Exists(full))
            {
                var leaf = Path.GetFileName(rawPath);
                var fallback = Path.Combine(rootDir, "index.html");
                if (!leaf.Contains('.') && File.Exists(fallback))
                {
                    full = fallback;
                }
                else
                {
                    ctx.Response.StatusCode = 404;
                    ctx.Response.Close();
                    return;
                }
            }

            var bytes = File.ReadAllBytes(full);
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = GetMimeType(full);
            ctx.Response.AddHeader("Access-Control-Allow-Origin", "*");
            ctx.Response.AddHeader("Cache-Control", "no-cache");
            ctx.Response.ContentLength64 = bytes.Length;
            ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
            ctx.Response.Close();
        }
        catch
        {
            try { ctx.Response.Close(); } catch { /* ignore */ }
        }
    }

    private static string GetMimeType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".wasm" => "application/wasm",
        ".js" or ".mjs" => "application/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".html" or ".htm" => "text/html; charset=utf-8",
        ".json" => "application/json; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".ico" => "image/x-icon",
        ".woff" => "font/woff",
        ".woff2" => "font/woff2",
        ".ttf" => "font/ttf",
        ".otf" => "font/otf",
        ".eot" => "application/vnd.ms-fontobject",
        _ => "application/octet-stream"
    };
}

/// <summary>
/// HOST_PARITY: WebViewSource — MAUI WebView loads <c>source:</c> (URL or HTML) in a native web engine.
/// Live macOS hosts WKWebView via <c>libTalkDSLWebView.dylib</c>; other OS shows a URL stand-in.
/// </summary>
internal sealed class LiveWebViewControl : NativeControlHost
{
    public static readonly StyledProperty<string?> SourceProperty =
        AvaloniaProperty.Register<LiveWebViewControl, string?>(nameof(Source));

    private IntPtr _nativeView;
    private string? _loadedSource;

    public string? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    static LiveWebViewControl()
    {
        SourceProperty.Changed.AddClassHandler<LiveWebViewControl>((c, _) => c.ApplySource());
    }

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        if (OperatingSystem.IsMacOS() && MacOsWkWebView.TryCreate(out var view))
        {
            _nativeView = view;
            ApplySource();
            return new PlatformHandle(view, "NSView");
        }

        return base.CreateNativeControlCore(parent);
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        if (_nativeView != IntPtr.Zero)
        {
            MacOsWkWebView.Release(_nativeView);
            _nativeView = IntPtr.Zero;
            _loadedSource = null;
        }

        base.DestroyNativeControlCore(control);
    }

    private void ApplySource()
    {
        if (_nativeView == IntPtr.Zero)
            return;
        var src = (Source ?? "").Trim();
        if (src.Length == 0)
            src = "about:blank";
        if (string.Equals(_loadedSource, src, StringComparison.Ordinal))
            return;
        if (MacOsWkWebView.TryLoad(_nativeView, src))
            _loadedSource = src;
    }

    /// <summary>Non-macOS / missing dylib: show the URL so the page still has content.</summary>
    public static Control BuildFallback(string? source)
    {
        var text = string.IsNullOrWhiteSpace(source) ? "about:blank" : source.Trim();
        return new Border
        {
            Background = Brushes.White,
            MinHeight = 200,
            Child = new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(12),
                Foreground = new SolidColorBrush(Color.Parse("#5B5670")),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            }
        };
    }
}

/// <summary>P/Invoke to Native/LiveWebView (WKWebView).</summary>
internal static class MacOsWkWebView
{
    private static IntPtr _lib;
    private static CreateFn? _create;
    private static LoadFn? _load;
    private static ReleaseFn? _release;
    private static bool _resolved;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr CreateFn();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void LoadFn(IntPtr view, IntPtr utf8);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ReleaseFn(IntPtr view);

    public static bool IsAvailable => EnsureLoaded();

    public static bool TryCreate(out IntPtr view)
    {
        view = IntPtr.Zero;
        if (!EnsureLoaded())
            return false;
        view = _create!();
        return view != IntPtr.Zero;
    }

    public static bool TryLoad(IntPtr view, string source)
    {
        if (!EnsureLoaded() || view == IntPtr.Zero)
            return false;
        var utf8 = Marshal.StringToCoTaskMemUTF8(source);
        try
        {
            _load!(view, utf8);
            return true;
        }
        finally
        {
            Marshal.FreeCoTaskMem(utf8);
        }
    }

    public static void Release(IntPtr view)
    {
        if (view == IntPtr.Zero || !EnsureLoaded())
            return;
        _release!(view);
    }

    private static bool EnsureLoaded()
    {
        if (_resolved)
            return _create is not null && _load is not null && _release is not null;
        _resolved = true;
        if (!OperatingSystem.IsMacOS())
            return false;

        foreach (var path in CandidatePaths())
        {
            if (!File.Exists(path))
                continue;
            if (!NativeLibrary.TryLoad(path, out _lib))
                continue;
            if (NativeLibrary.TryGetExport(_lib, "TalkDSL_WebView_Create", out var create) &&
                NativeLibrary.TryGetExport(_lib, "TalkDSL_WebView_Load", out var load) &&
                NativeLibrary.TryGetExport(_lib, "TalkDSL_WebView_Release", out var release))
            {
                _create = Marshal.GetDelegateForFunctionPointer<CreateFn>(create);
                _load = Marshal.GetDelegateForFunctionPointer<LoadFn>(load);
                _release = Marshal.GetDelegateForFunctionPointer<ReleaseFn>(release);
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> CandidatePaths()
    {
        var baseDir = AppContext.BaseDirectory;
        yield return Path.Combine(baseDir, "libTalkDSLWebView.dylib");
        yield return Path.Combine(baseDir, "Native", "LiveWebView", "libTalkDSLWebView.dylib");
        yield return Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Native", "LiveWebView", "libTalkDSLWebView.dylib"));
    }
}
