namespace St2Native.Core.Emitters;

/// <summary>
/// Android identity for <see cref="NativeEmissionMode.NativeCompose"/>.
/// Distinct from Existing (<c>com.talkdsl.*</c>) and Standalone (<c>com.{slug}</c>)
/// so a Native Compose install does not overwrite those packages.
/// </summary>
internal static class NativeComposeBrand
{
    public static string PackageFor(string? projectName)
    {
        var slug = Sanitize(projectName ?? "app");
        return $"com.{slug}.compose.app";
    }

    public static string AppIdFor(string? projectName)
    {
        var slug = Sanitize(projectName ?? "app");
        return $"com.{slug}.compose";
    }

    public static string JavaSourceRelativePath(string? projectName)
        => Path.Combine(PackageFor(projectName).Split('.'));

    public static string Sanitize(string name)
    {
        var chars = name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray();
        var slug = new string(chars);
        if (slug.Length == 0) slug = "app";
        if (char.IsDigit(slug[0])) slug = "app" + slug;
        return slug;
    }
}
