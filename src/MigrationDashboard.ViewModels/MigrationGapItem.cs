using St2Native.Core.Migration.Maui;

namespace MigrationDashboard.ViewModels;

/// <summary>One <c>MigrationGaps/*.md</c> file written by the Xamarin migrator.</summary>
public sealed record MigrationGapItem(
    string FilePath,
    string Title,
    string Category,
    string Source,
    bool IsResolved,
    string WhatToDo,
    string AgentPrompt,
    string Markdown)
{
    public string StatusText => IsResolved ? "Resolved" : "Open";

    public static MigrationGapItem Load(string path)
    {
        var md = File.ReadAllText(path);
        var lines = md.Replace("\r\n", "\n").Split('\n');
        var title = lines.FirstOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal))?[2..].Trim()
            ?? Path.GetFileNameWithoutExtension(path);
        const string prefix = "Migration gap — ";
        if (title.StartsWith(prefix, StringComparison.Ordinal))
            title = title[prefix.Length..];

        return new MigrationGapItem(
            path,
            title,
            Bullet(lines, "Category") ?? "",
            Bullet(lines, "Source") ?? "",
            MauiResolvedGapStore.IsResolvedMarkdown(md),
            Section(lines, "## What to do"),
            Fenced(Section(lines, "## Agent prompt")),
            md);
    }

    private static string? Bullet(string[] lines, string name)
    {
        var marker = $"- **{name}:**";
        var line = lines.FirstOrDefault(l => l.StartsWith(marker, StringComparison.Ordinal));
        return line?[marker.Length..].Trim().Trim('`');
    }

    private static string Section(string[] lines, string heading)
    {
        var start = Array.FindIndex(lines, l => l.StartsWith(heading, StringComparison.Ordinal));
        if (start < 0)
            return "";
        var body = lines.Skip(start + 1).TakeWhile(l => !l.StartsWith("## ", StringComparison.Ordinal));
        return string.Join('\n', body).Trim();
    }

    private static string Fenced(string section)
    {
        var lines = section.Split('\n');
        var open = Array.FindIndex(lines, l => l.StartsWith("```", StringComparison.Ordinal));
        if (open < 0)
            return section;
        var close = Array.FindIndex(lines, open + 1, l => l.StartsWith("```", StringComparison.Ordinal));
        return string.Join('\n', lines[(open + 1)..(close < 0 ? lines.Length : close)]).Trim();
    }
}
