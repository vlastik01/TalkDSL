using St2Native.Core.Migration.Maui;
using Xunit;

namespace St2Native.Core.Tests;

public class MauiFontAliasTests
{
    [Fact]
    public void WriteMauiFontAliases_maps_AddFont_alias_to_file_stem()
    {
        var root = Path.Combine(Path.GetTempPath(), "ss-font-alias-" + Guid.NewGuid().ToString("N"));
        var assets = Path.Combine(root, "Assets");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "MauiProgram.cs"),
            """
            fonts.AddFont("Inter-Regular.ttf", "InterRegular");
            fonts.AddFont("MaterialIconsRound-Regular.otf", "MaterialIcons");
            """);
        try
        {
            MauiMigrator.WriteMauiFontAliases(root, assets);
            var text = File.ReadAllText(Path.Combine(assets, MauiMigrator.FontAliasesFileName));
            Assert.Contains("MaterialIcons=MaterialIconsRound-Regular", text, StringComparison.Ordinal);
            Assert.Contains("InterRegular=Inter-Regular", text, StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* best-effort */ }
        }
    }
}
