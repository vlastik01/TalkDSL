using SkiaSharp;
using Svg.Skia;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// MAUI Resizetizer turns <c>Resources/Images/*.svg</c> into PNG before the page draws them.
/// Live and a fresh migrate do the same so <c>Image source: 'icon.png'</c> is a bitmap.
/// </summary>
public static class MauiSvgRaster
{
    public static byte[]? ToPng(string svgPath)
    {
        if (string.IsNullOrWhiteSpace(svgPath) || !File.Exists(svgPath))
            return null;

        using var svg = new SKSvg();
        if (svg.Load(svgPath) is null || svg.Picture is null)
            return null;

        var bounds = svg.Picture.CullRect;
        if (bounds.Width < 1 || bounds.Height < 1)
            return null;

        var scale = 512.0 / Math.Max(bounds.Width, bounds.Height);
        if (scale < 1) scale = 1;
        if (scale > 8) scale = 8;

        var width = Math.Max(1, (int)Math.Ceiling(bounds.Width * scale));
        var height = Math.Max(1, (int)Math.Ceiling(bounds.Height * scale));
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        if (surface is null)
            return null;

        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Scale((float)scale);
        canvas.Translate(-bounds.Left, -bounds.Top);
        canvas.DrawPicture(svg.Picture);
        canvas.Flush();

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data?.ToArray();
    }

    /// <summary>Write <c>name.png</c> beside <c>name.svg</c>. Returns the png leaf name.</summary>
    public static string? WritePngSibling(string svgPath)
    {
        var bytes = ToPng(svgPath);
        if (bytes is null || bytes.Length < 8)
            return null;

        var pngPath = Path.ChangeExtension(svgPath, ".png");
        File.WriteAllBytes(pngPath, bytes);
        return Path.GetFileName(pngPath);
    }

    public static List<string> WritePngSiblings(string directory)
    {
        var written = new List<string>();
        if (!Directory.Exists(directory))
            return written;

        foreach (var svg in Directory.EnumerateFiles(directory, "*.svg", SearchOption.TopDirectoryOnly))
        {
            try
            {
                var name = WritePngSibling(svg);
                if (name is not null)
                    written.Add(name);
            }
            catch
            {
                // one broken svg should not drop the rest of the asset copy
            }
        }

        return written;
    }
}
