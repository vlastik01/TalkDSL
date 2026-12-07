using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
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
        // Prefer ARGB32 — FlashCap AVFoundation RGB32 delivers a solid-blue placeholder on Mac.
        var characteristic =
            PickCharacteristic(descriptor.Characteristics, 640, 480)
            ?? PickCharacteristic(descriptor.Characteristics, 1280, 720)
            ?? descriptor.Characteristics
                .OrderByDescending(FormatPreference)
                .FirstOrDefault()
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
                // FlashCap reuses an oversized array; trim to the real BMP payload and fix bfSize.
                var toWrite = TrimBmpPayload(frame) ?? frame;
                var ext = LooksLikeJpeg(toWrite) ? "jpg" : LooksLikeBmp(toWrite) ? "bmp" : "bin";
                var path = Path.Combine(Path.GetTempPath(), $"talkdsl-capture-{captureSeq}.{ext}");
                File.WriteAllBytes(path, toWrite);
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

            // Keep only the declared BMP payload — FlashCap's array is often a max-size reuse
            // (e.g. 8MB) while the header describes 640×480 / 1280×720.
            var owned = TrimBmpPayload(raw) ?? CopyBytes(raw);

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
                    var bmp = DecodeFrame(forUi);
                    if (bmp is not null)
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

    /// <summary>
    /// Decode FlashCap BMP into Avalonia. Prefer a manual BGRA WriteableBitmap — Mac ARGB32
    /// frames use biCompression='BGRA', which Avalonia's BMP decoder often rejects, and RGB32
    /// frames from AVFoundation are a solid-blue stub.
    /// </summary>
    private static Bitmap? DecodeFrame(byte[] data)
    {
        if (LooksLikeJpeg(data))
        {
            using var ms = new MemoryStream(data, writable: false);
            return new Bitmap(ms);
        }

        if (!TryReadBmpHeader(data, out var width, out var height, out var bpp, out var offset, out var compression))
            return null;

        if (bpp == 32 && offset + width * height * 4 <= data.Length)
        {
            // ARGB32 path (BGRA fourcc) or BI_RGB 32 — copy BGRA into WriteableBitmap.
            // BMP is bottom-up when biHeight is positive (FlashCap always writes positive height).
            var wb = new WriteableBitmap(
                new PixelSize(width, height),
                new Vector(96, 96),
                PixelFormat.Bgra8888,
                AlphaFormat.Opaque);
            using (var fb = wb.Lock())
            {
                var srcStride = width * 4;
                for (var y = 0; y < height; y++)
                {
                    var srcY = height - 1 - y;
                    var srcIndex = offset + srcY * srcStride;
                    // Force opaque alpha — FlashCap RGB32 leaves A=0 which would punch through.
                    if (compression == 0)
                    {
                        for (var x = 0; x < width; x++)
                        {
                            var si = srcIndex + x * 4;
                            var di = y * fb.RowBytes + x * 4;
                            Marshal.WriteByte(fb.Address + di, data[si]);
                            Marshal.WriteByte(fb.Address + di + 1, data[si + 1]);
                            Marshal.WriteByte(fb.Address + di + 2, data[si + 2]);
                            Marshal.WriteByte(fb.Address + di + 3, 0xFF);
                        }
                    }
                    else
                    {
                        Marshal.Copy(data, srcIndex, fb.Address + y * fb.RowBytes, srcStride);
                    }
                }
            }

            return wb;
        }

        // 24-bpp / other: fall back to Avalonia BMP decoder with a corrected bfSize.
        var trimmed = TrimBmpPayload(data) ?? data;
        using (var ms = new MemoryStream(trimmed, writable: false))
            return new Bitmap(ms);
    }

    private static bool TryReadBmpHeader(
        byte[] data,
        out int width,
        out int height,
        out short bpp,
        out int offset,
        out int compression)
    {
        width = height = offset = compression = 0;
        bpp = 0;
        if (!LooksLikeBmp(data) || data.Length < 54)
            return false;

        offset = BitConverter.ToInt32(data, 10);
        width = BitConverter.ToInt32(data, 18);
        height = Math.Abs(BitConverter.ToInt32(data, 22));
        bpp = BitConverter.ToInt16(data, 28);
        compression = BitConverter.ToInt32(data, 30);
        return width > 0 && height > 0 && bpp > 0 && offset >= 54;
    }

    /// <summary>
    /// FlashCap's ExtractImage/CopyImage array is often larger than the BMP it describes
    /// (reused max-size buffer). Return a correctly sized copy with bfSize patched.
    /// </summary>
    private static byte[]? TrimBmpPayload(byte[] data)
    {
        if (!TryReadBmpHeader(data, out var width, out var height, out var bpp, out var offset, out _))
            return null;

        var bytesPerPixel = bpp / 8;
        if (bytesPerPixel <= 0)
            return null;

        // Row stride is DWORD-aligned for BI_RGB; FlashCap ARGB32 uses tightly packed BGRA.
        var stride = bpp == 32
            ? width * 4
            : ((width * bpp + 31) / 32) * 4;
        var need = offset + stride * height;
        if (need <= 0 || need > data.Length)
            return null;

        if (need == data.Length && BitConverter.ToInt32(data, 2) == need)
            return data;

        var trimmed = new byte[need];
        Buffer.BlockCopy(data, 0, trimmed, 0, need);
        BitConverter.TryWriteBytes(trimmed.AsSpan(2), need); // bfSize
        return trimmed;
    }

    private static byte[] CopyBytes(byte[] raw)
    {
        var owned = new byte[raw.Length];
        Buffer.BlockCopy(raw, 0, owned, 0, raw.Length);
        return owned;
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
            .OrderByDescending(FormatPreference)
            .ThenByDescending(c => c.FramesPerSecond.Numerator / (double)Math.Max(1, c.FramesPerSecond.Denominator))
            .FirstOrDefault();
    }

    /// <summary>
    /// ARGB32 is the only packed format FlashCap AVFoundation reliably fills on Mac.
    /// RGB32 comes back as a solid-blue frame; YUYV/UYVY Auto-transcode is also broken there.
    /// </summary>
    private static int FormatPreference(VideoCharacteristics c)
    {
        var fmt = c.PixelFormat.ToString();
        if (fmt.Equals("ARGB32", StringComparison.OrdinalIgnoreCase)) return 100;
        if (fmt.Equals("BGRA", StringComparison.OrdinalIgnoreCase)) return 90;
        // Explicitly demote RGB32 — solid blue stub on Mac AVFoundation.
        if (fmt.Equals("RGB32", StringComparison.OrdinalIgnoreCase)) return -50;
        if (fmt.Contains("RGB", StringComparison.OrdinalIgnoreCase)) return 10;
        return 0;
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
