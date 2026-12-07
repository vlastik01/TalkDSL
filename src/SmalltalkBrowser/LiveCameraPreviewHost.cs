using System.Diagnostics;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FlashCap;

namespace SmalltalkBrowser;

/// <summary>
/// Live Avalonia host for TalkDSL <c>CameraView</c> — Mac FaceTime / AVFoundation via FlashCap.
/// Survives MVU rebuilds: one preview <see cref="Bitmap"/> sink attached to a retained Image.
/// </summary>
internal sealed class LiveCameraPreviewHost : IDisposable
{
    private readonly object _gate = new();
    private CaptureDevice? _device;
    private CancellationTokenSource? _cts;
    private int _frameGate; // 0 = free, 1 = UI update in flight
    private long _lastFrameMs;
    private string? _deviceName;
    private int _handledCaptureSeq = -1;
    private byte[]? _lastFrameBytes;

    public string? DeviceName
    {
        get { lock (_gate) return _deviceName; }
    }

    public bool IsRunning
    {
        get { lock (_gate) return _device is { IsRunning: true }; }
    }

    public Action<string>? StatusChanged { get; set; }
    public Action<Bitmap>? FrameReady { get; set; }
    public Action<string>? CaptureSaved { get; set; }

    public static IReadOnlyList<string> ListCameraNames()
    {
        try
        {
            return new CaptureDevices()
                .EnumerateDescriptors()
                .Select(d => d.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .ToList();
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[LiveCamera] enumerate failed: " + ex.Message);
            return Array.Empty<string>();
        }
    }

    public async Task StartAsync(CancellationToken ct = default)
    {
        CaptureDevice? previous;
        lock (_gate)
        {
            if (_device is { IsRunning: true })
                return;
            previous = _device;
            _device = null;
        }

        if (previous is not null)
        {
            try { await previous.StopAsync().ConfigureAwait(false); } catch { /* best-effort */ }
            try { await previous.DisposeAsync().ConfigureAwait(false); } catch { /* best-effort */ }
        }

        var descriptors = new CaptureDevices().EnumerateDescriptors().ToArray();
        if (descriptors.Length == 0)
            throw new InvalidOperationException(
                "No camera found. On macOS grant Camera access for the TalkDSL / Terminal / Cursor host.");

        var descriptor = descriptors[0];
        // Prefer 640×480 for Live preview — 1280×720 RGB BMP frames are ~8MB and stress Avalonia.
        var characteristic =
            PickCharacteristic(descriptor.Characteristics, 640, 480)
            ?? PickCharacteristic(descriptor.Characteristics, 1280, 720)
            ?? descriptor.Characteristics.FirstOrDefault()
            ?? throw new InvalidOperationException("Camera has no usable video formats.");

        var localCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        CaptureDevice device = await descriptor.OpenAsync(
            characteristic,
            TranscodeFormats.Auto,
            OnFrame,
            localCts.Token).ConfigureAwait(false);

        await device.StartAsync(localCts.Token).ConfigureAwait(false);

        lock (_gate)
        {
            _cts = localCts;
            _device = device;
            _deviceName = descriptor.Name;
        }

        ReportStatus("Preview: " + descriptor.Name);
    }

    public async Task StopAsync()
    {
        CaptureDevice? device;
        CancellationTokenSource? cts;
        lock (_gate)
        {
            device = _device;
            cts = _cts;
            _device = null;
            _cts = null;
        }

        if (cts is not null)
        {
            try { cts.Cancel(); } catch { /* ignore */ }
            cts.Dispose();
        }

        if (device is null)
            return;

        try { await device.StopAsync().ConfigureAwait(false); } catch { /* ignore */ }
        try { await device.DisposeAsync().ConfigureAwait(false); } catch { /* ignore */ }
        ReportStatus("Preview stopped");
    }

    /// <summary>
    /// When <paramref name="captureSeq"/> advances, write a private copy of the latest frame to temp.
    /// Safe to call from the MVU render path — file IO is posted off-thread.
    /// </summary>
    public void HandleCaptureRequest(int captureSeq)
    {
        if (captureSeq <= 0) return;

        byte[]? frame;
        lock (_gate)
        {
            if (captureSeq == _handledCaptureSeq) return;
            _handledCaptureSeq = captureSeq;
            // Defensive copy — FlashCap reuses the ExtractImage buffer across frames.
            frame = _lastFrameBytes is null ? null : (byte[])_lastFrameBytes.Clone();
        }

        if (frame is null || frame.Length == 0)
        {
            ReportStatus("Capture failed: no frame yet — Start preview first");
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                var ext = LooksLikeJpeg(frame) ? "jpg" : LooksLikeBmp(frame) ? "bmp" : "bin";
                var path = Path.Combine(Path.GetTempPath(), $"talkdsl-capture-{captureSeq}.{ext}");
                File.WriteAllBytes(path, frame);
                CaptureSaved?.Invoke(path);
                ReportStatus("Captured " + path);
            }
            catch (Exception ex)
            {
                ReportStatus("Capture failed: " + ex.Message);
                Debug.WriteLine("[LiveCamera] capture: " + ex);
            }
        });
    }

    private void OnFrame(PixelBufferScope scope)
    {
        try
        {
            // FlashCap reuses the same byte[] for ExtractImage across callbacks — always copy.
            var raw = scope.Buffer.ExtractImage();
            if (raw is null || raw.Length == 0)
                return;

            var owned = new byte[raw.Length];
            Buffer.BlockCopy(raw, 0, owned, 0, raw.Length);

            lock (_gate)
                _lastFrameBytes = owned;

            var now = Environment.TickCount64;
            // ~12 fps UI cap — decoding large BMP frames is expensive.
            if (now - _lastFrameMs < 80)
                return;
            if (Interlocked.CompareExchange(ref _frameGate, 1, 0) != 0)
                return;
            _lastFrameMs = now;

            var forUi = owned;
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    using var ms = new MemoryStream(forUi, writable: false);
                    var bmp = new Bitmap(ms);
                    FrameReady?.Invoke(bmp);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[LiveCamera] frame decode: " + ex.Message);
                }
                finally
                {
                    Interlocked.Exchange(ref _frameGate, 0);
                }
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[LiveCamera] OnFrame: " + ex.Message);
        }
        // Do not call scope.ReleaseNow() — FlashCap disposes the scope when the callback returns.
        // Double-release was observed to abort the process under load (e.g. Capture + rebuild).
    }

    private static bool LooksLikeJpeg(byte[] data)
        => data.Length > 2 && data[0] == 0xFF && data[1] == 0xD8;

    private static bool LooksLikeBmp(byte[] data)
        => data.Length > 2 && data[0] == (byte)'B' && data[1] == (byte)'M';

    private static VideoCharacteristics? PickCharacteristic(
        IEnumerable<VideoCharacteristics> all,
        int width,
        int height)
    {
        return all
            .Where(c => c.Width == width && c.Height == height)
            .OrderByDescending(c => c.ToString().Contains("RGB32", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(c => c.ToString().Contains("30.", StringComparison.Ordinal))
            .FirstOrDefault();
    }

    private void ReportStatus(string text)
    {
        try { StatusChanged?.Invoke(text); } catch { /* best-effort */ }
    }

    public void Dispose()
    {
        try { StopAsync().GetAwaiter().GetResult(); } catch { /* ignore */ }
    }
}
