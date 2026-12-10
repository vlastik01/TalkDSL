using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class MauiSvgRasterTests
{
    [Fact]
    public void Svg_sibling_is_a_png_bitmap()
    {
        var dir = Path.Combine(Path.GetTempPath(), "talkdsl-svg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var svg = Path.Combine(dir, "icon.svg");
            File.WriteAllText(svg, """
                <svg xmlns="http://www.w3.org/2000/svg" width="24" height="24" viewBox="0 0 24 24">
                  <circle cx="12" cy="12" r="8" fill="#3E8EED"/>
                </svg>
                """);

            var leaf = MauiSvgRaster.WritePngSibling(svg);
            Assert.Equal("icon.png", leaf);
            var png = File.ReadAllBytes(Path.Combine(dir, "icon.png"));
            Assert.True(png.Length > 8);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, png[..4]);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
