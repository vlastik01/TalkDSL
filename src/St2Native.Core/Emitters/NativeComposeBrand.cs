namespace St2Native.Core.Emitters;

/// <summary>
/// Android / iOS identity for <see cref="NativeEmissionMode.NativeUi"/>.
/// Distinct from Existing (<c>com.talkdsl.*</c>), Standalone (<c>com.{slug}</c>),
/// and the earlier Native Compose package (<c>com.{slug}.compose</c>)
/// so a NativeUI install does not overwrite those packages.
/// </summary>
internal static class NativeComposeBrand
{
    public static string PackageFor(string? projectName)
    {
        var slug = Sanitize(projectName ?? "app");
        return $"com.{slug}.nativeui.app";
    }

    public static string AppIdFor(string? projectName)
    {
        var slug = Sanitize(projectName ?? "app");
        return $"com.{slug}.nativeui";
    }

    public static string BundleIdFor(string? projectName) => AppIdFor(projectName);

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
