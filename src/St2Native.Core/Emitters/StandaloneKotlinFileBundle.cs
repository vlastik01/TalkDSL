namespace St2Native.Core.Emitters;

/// <summary>
/// Marker / docs only — multi-file Standalone emit lives on <see cref="KotlinEmitter.EmitFiles"/>.
/// </summary>
internal static class StandaloneKotlinFileBundle
{
    public static string JoinForPreview(IReadOnlyList<KotlinEmitFile> files)
    {
        var parts = new List<string>(files.Count);
        foreach (var f in files)
        {
            parts.Add($"// ===== {f.RelativePath} =====\n{f.Contents.TrimEnd()}\n");
        }
        return string.Join("\n", parts);
    }
}
