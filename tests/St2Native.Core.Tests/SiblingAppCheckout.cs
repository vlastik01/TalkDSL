namespace St2Native.Core.Tests;

/// <summary>
/// Finds a TalkDSL app inside a git repository cloned next to the TalkDSL folder.
/// </summary>
internal static class SiblingAppCheckout
{
    public static string? TryFindApp(string name)
    {
        var talkdsl = TalkDslRoot();
        var parent = talkdsl?.Parent;
        if (parent is null)
            return null;

        var folderName = name + "-TalkDSL";
        foreach (var sibling in parent.EnumerateDirectories())
        {
            if (string.Equals(sibling.FullName, talkdsl!.FullName, StringComparison.Ordinal))
                continue;
            if (!IsGitRepo(sibling.FullName))
                continue;
            var match = FindAppFolder(sibling.FullName, folderName);
            if (match is not null)
                return match;
        }

        return null;
    }

    public static string App(string name)
        => TryFindApp(name)
           ?? throw new InvalidOperationException(
               $"No sibling repository contains {name}-TalkDSL. Clone the app next to the TalkDSL folder.");

    private static DirectoryInfo? TalkDslRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TalkDSL.sln")))
                return dir;
        }

        return null;
    }

    private static string? FindAppFolder(string repo, string folderName)
    {
        foreach (var dir in Directory.EnumerateDirectories(repo, folderName, SearchOption.AllDirectories))
        {
            if (Directory.Exists(Path.Combine(dir, "Shared")) || Directory.Exists(Path.Combine(dir, "Tests")))
                return dir;
        }

        return null;
    }

    private static bool IsGitRepo(string path)
    {
        var git = Path.Combine(path, ".git");
        return Directory.Exists(git) || File.Exists(git);
    }
}
