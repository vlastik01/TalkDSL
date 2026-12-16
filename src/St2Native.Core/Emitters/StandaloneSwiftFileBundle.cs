namespace St2Native.Core.Emitters;

internal static class StandaloneSwiftFileBundle
{
    public static string JoinForPreview(IReadOnlyList<SwiftEmitFile> files)
    {
        var parts = new List<string>(files.Count);
        foreach (var f in files)
            parts.Add($"// ===== {f.RelativePath} =====\n{f.Contents.TrimEnd()}\n");
        return string.Join("\n", parts);
    }
}
