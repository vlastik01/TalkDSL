using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;

namespace SmalltalkBrowser;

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
