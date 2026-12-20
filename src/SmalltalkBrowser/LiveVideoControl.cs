using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;

namespace SmalltalkBrowser;

/// <summary>
/// HOST_PARITY: VideoPlayback — MAUI Video plays <c>source:</c> (URL or file) in the platform player.
/// Live macOS hosts AVPlayerView via <c>libTalkDSLVideo.dylib</c>; other OS shows a stand-in.
/// </summary>
internal sealed class LiveVideoControl : NativeControlHost
{
    public static readonly StyledProperty<string?> SourceProperty =
        AvaloniaProperty.Register<LiveVideoControl, string?>(nameof(Source));

    public static readonly StyledProperty<bool> AutoPlayProperty =
        AvaloniaProperty.Register<LiveVideoControl, bool>(nameof(AutoPlay), true);

    public static readonly StyledProperty<bool> TransportControlsProperty =
        AvaloniaProperty.Register<LiveVideoControl, bool>(nameof(TransportControls), true);

    public static readonly StyledProperty<bool> IsLoopingProperty =
        AvaloniaProperty.Register<LiveVideoControl, bool>(nameof(IsLooping));

    public static readonly StyledProperty<string?> PlayStateProperty =
        AvaloniaProperty.Register<LiveVideoControl, string?>(nameof(PlayState));

    public static readonly StyledProperty<double> SeekToProperty =
        AvaloniaProperty.Register<LiveVideoControl, double>(nameof(SeekTo), -1);

    private IntPtr _nativeView;
    private string? _appliedPlayState;
    private double _appliedSeek = -1;
    private GCHandle _self;
    private int _lastPositionSecond = -1;

    /// <summary>MAUI <c>VideoStatus</c>: notReady, playing, paused.</summary>
    public Action<string>? StatusChanged { get; set; }
    public Action<double>? PositionChanged { get; set; }
    public Action<double>? DurationChanged { get; set; }

    public string? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public bool AutoPlay { get => GetValue(AutoPlayProperty); set => SetValue(AutoPlayProperty, value); }
    public bool TransportControls { get => GetValue(TransportControlsProperty); set => SetValue(TransportControlsProperty, value); }
    public bool IsLooping { get => GetValue(IsLoopingProperty); set => SetValue(IsLoopingProperty, value); }
    public string? PlayState { get => GetValue(PlayStateProperty); set => SetValue(PlayStateProperty, value); }
    public double SeekTo { get => GetValue(SeekToProperty); set => SetValue(SeekToProperty, value); }

    static LiveVideoControl()
    {
        SourceProperty.Changed.AddClassHandler<LiveVideoControl>((c, _) => c.Configure());
        TransportControlsProperty.Changed.AddClassHandler<LiveVideoControl>((c, _) => c.Configure());
        IsLoopingProperty.Changed.AddClassHandler<LiveVideoControl>((c, _) => c.Configure());
        PlayStateProperty.Changed.AddClassHandler<LiveVideoControl>((c, _) => c.ApplyPlayState());
        SeekToProperty.Changed.AddClassHandler<LiveVideoControl>((c, _) => c.ApplySeek());
    }

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        if (OperatingSystem.IsMacOS() && MacOsAvPlayerView.TryCreate(out var view))
        {
            _nativeView = view;
            _self = GCHandle.Alloc(this);
            _lastPositionSecond = -1;
            MacOsAvPlayerView.SetCallback(view, GCHandle.ToIntPtr(_self));
            Configure();
            ApplyPlayState();
            _appliedSeek = SeekTo;
            return new PlatformHandle(view, "NSView");
        }

        return base.CreateNativeControlCore(parent);
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        if (_nativeView != IntPtr.Zero)
        {
            MacOsAvPlayerView.Release(_nativeView);
            _nativeView = IntPtr.Zero;
            _appliedPlayState = null;
            _appliedSeek = -1;
            if (_self.IsAllocated) _self.Free();
        }

        base.DestroyNativeControlCore(control);
    }

    private void Configure()
    {
        if (_nativeView == IntPtr.Zero)
            return;
        var autoPlay = AutoPlay && !IsPausedOrStopped(PlayState);
        MacOsAvPlayerView.Configure(_nativeView, Source ?? "", autoPlay, TransportControls, IsLooping);
    }

    private void ApplyPlayState()
    {
        if (_nativeView == IntPtr.Zero)
            return;
        var state = (PlayState ?? "").Trim().TrimStart('#').ToLowerInvariant();
        if (state.Length == 0 || state == _appliedPlayState)
            return;
        _appliedPlayState = state;
        var cmd = state switch
        {
            "play" or "playing" => 0,
            "pause" or "paused" => 1,
            "stop" or "stopped" => 2,
            _ => -1
        };
        if (cmd >= 0)
            MacOsAvPlayerView.Command(_nativeView, cmd);
    }

    private void ApplySeek()
    {
        if (_nativeView == IntPtr.Zero)
            return;
        var seek = SeekTo;
        if (seek < 0 || Math.Abs(seek - _appliedSeek) < 0.001)
            return;
        _appliedSeek = seek;
        MacOsAvPlayerView.Seek(_nativeView, seek);
    }

    internal void OnNative(int kind, double value)
    {
        switch (kind)
        {
            case 0:
                StatusChanged?.Invoke(value switch { 1 => "playing", 2 => "paused", _ => "notReady" });
                break;
            case 1:
                var second = (int)Math.Floor(Math.Max(0, value));
                if (second == _lastPositionSecond) return;
                _lastPositionSecond = second;
                PositionChanged?.Invoke(second);
                break;
            case 2:
                DurationChanged?.Invoke(Math.Floor(Math.Max(0, value)));
                break;
        }
    }

    private static bool IsPausedOrStopped(string? state)
    {
        var s = (state ?? "").Trim().TrimStart('#').ToLowerInvariant();
        return s is "pause" or "paused" or "stop" or "stopped";
    }

    /// <summary>Non-macOS / missing dylib: a black frame with the source so the page keeps its shape.</summary>
    public static Control BuildFallback(string? source) =>
        new Border
        {
            Background = Brushes.Black,
            MinHeight = 200,
            Child = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(source) ? "No video" : source.Trim(),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(12),
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            }
        };
}

/// <summary>P/Invoke to Native/LiveVideo (AVPlayerView).</summary>
internal static class MacOsAvPlayerView
{
    private static CreateFn? _create;
    private static ConfigureFn? _configure;
    private static CommandFn? _command;
    private static ReleaseFn? _release;
    private static SeekFn? _seek;
    private static SetCallbackFn? _setCallback;
    private static readonly NativeCallback Callback = OnNativeCallback;
    private static readonly IntPtr CallbackPtr = Marshal.GetFunctionPointerForDelegate(Callback);
    private static bool _resolved;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void NativeCallback(IntPtr context, int kind, double value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SeekFn(IntPtr view, double seconds);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetCallbackFn(IntPtr view, IntPtr callback, IntPtr context);

    private static void OnNativeCallback(IntPtr context, int kind, double value)
    {
        if (context == IntPtr.Zero) return;
        if (GCHandle.FromIntPtr(context).Target is LiveVideoControl control)
            control.OnNative(kind, value);
    }

    public static void SetCallback(IntPtr view, IntPtr context)
    {
        if (EnsureLoaded() && view != IntPtr.Zero && _setCallback is not null)
            _setCallback(view, CallbackPtr, context);
    }

    public static void Seek(IntPtr view, double seconds)
    {
        if (EnsureLoaded() && view != IntPtr.Zero && _seek is not null)
            _seek(view, seconds);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr CreateFn();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ConfigureFn(IntPtr view, IntPtr utf8, int autoPlay, int controls, int loop);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void CommandFn(IntPtr view, int cmd);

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

    public static void Configure(IntPtr view, string source, bool autoPlay, bool controls, bool loop)
    {
        if (!EnsureLoaded() || view == IntPtr.Zero)
            return;
        var utf8 = Marshal.StringToCoTaskMemUTF8(source);
        try
        {
            _configure!(view, utf8, autoPlay ? 1 : 0, controls ? 1 : 0, loop ? 1 : 0);
        }
        finally
        {
            Marshal.FreeCoTaskMem(utf8);
        }
    }

    public static void Command(IntPtr view, int cmd)
    {
        if (EnsureLoaded() && view != IntPtr.Zero)
            _command!(view, cmd);
    }

    public static void Release(IntPtr view)
    {
        if (view != IntPtr.Zero && EnsureLoaded())
            _release!(view);
    }

    private static bool EnsureLoaded()
    {
        if (_resolved)
            return _create is not null;
        _resolved = true;
        if (!OperatingSystem.IsMacOS())
            return false;

        foreach (var path in CandidatePaths())
        {
            if (!File.Exists(path) || !NativeLibrary.TryLoad(path, out var lib))
                continue;
            if (NativeLibrary.TryGetExport(lib, "TalkDSL_Video_Create", out var create) &&
                NativeLibrary.TryGetExport(lib, "TalkDSL_Video_Configure", out var configure) &&
                NativeLibrary.TryGetExport(lib, "TalkDSL_Video_Command", out var command) &&
                NativeLibrary.TryGetExport(lib, "TalkDSL_Video_Release", out var release))
            {
                _configure = Marshal.GetDelegateForFunctionPointer<ConfigureFn>(configure);
                _command = Marshal.GetDelegateForFunctionPointer<CommandFn>(command);
                _release = Marshal.GetDelegateForFunctionPointer<ReleaseFn>(release);
                _create = Marshal.GetDelegateForFunctionPointer<CreateFn>(create);
                if (NativeLibrary.TryGetExport(lib, "TalkDSL_Video_Seek", out var seek))
                    _seek = Marshal.GetDelegateForFunctionPointer<SeekFn>(seek);
                if (NativeLibrary.TryGetExport(lib, "TalkDSL_Video_SetCallback", out var setCallback))
                    _setCallback = Marshal.GetDelegateForFunctionPointer<SetCallbackFn>(setCallback);
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> CandidatePaths()
    {
        var baseDir = AppContext.BaseDirectory;
        yield return Path.Combine(baseDir, "libTalkDSLVideo.dylib");
        yield return Path.Combine(baseDir, "Native", "LiveVideo", "libTalkDSLVideo.dylib");
    }
}
