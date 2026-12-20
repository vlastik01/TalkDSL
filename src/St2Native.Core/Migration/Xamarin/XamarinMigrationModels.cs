namespace St2Native.Core.Migration.Xamarin;

public enum XamarinProjectLayout
{
    /// <summary>One MAUI project; platform heads move to <c>Platforms/&lt;Os&gt;/</c>.</summary>
    SingleProject,

    /// <summary>Shared MAUI class library plus one head project per platform, like the Xamarin solution.</summary>
    MultiProject
}

public sealed record XamarinMigrationOptions(XamarinProjectLayout Layout = XamarinProjectLayout.SingleProject);

public enum XamarinProjectKind
{
    Shared,
    Android,
    iOS,
    Other
}

public sealed record XamarinProjectInfo(
    XamarinProjectKind Kind,
    string Name,
    string ProjectFile,
    string Directory,
    IReadOnlyList<XamarinPackageReference> Packages)
{
    /// <summary>Full paths of the <c>.csproj</c> files this project references.</summary>
    public IReadOnlyList<string> ProjectReferences { get; init; } = [];

    /// <summary>Unit / UI test project or device test runner.</summary>
    public bool IsTest { get; init; }

    /// <summary>iOS app extension (autofill, share, widget, …), not an app head.</summary>
    public bool IsAppExtension { get; init; }

    /// <summary>Has a source file calling <c>LoadApplication(</c>, i.e. it starts the Forms app.</summary>
    public bool StartsFormsApp { get; init; }

    public bool IsSdkStyle { get; init; }
}

public sealed record XamarinPackageReference(string Id, string? Version);

public enum MigrationFileAction
{
    /// <summary>Rewritten for MAUI (namespaces, base classes, startup calls).</summary>
    Converted,

    /// <summary>Copied byte-for-byte.</summary>
    Copied,

    /// <summary>Copied but excluded from compilation until ported (custom renderers / effects).</summary>
    ExcludedFromBuild,

    /// <summary>New file the migrator generated (project files, <c>MauiProgram.cs</c>, …).</summary>
    Added,

    /// <summary>Not carried over (Xamarin-only build artifacts).</summary>
    Skipped
}

public sealed record MigrationFileEntry(
    MigrationFileAction Action,
    string? SourcePath,
    string OutputPath,
    string? Note = null);

public sealed record XamarinMigrationGap(
    string Category,
    string Subject,
    string Source,
    string Message,
    string WhatToDo);

public sealed class XamarinMigrationResult
{
    public required string AppName { get; init; }
    public required string SourceDirectory { get; init; }
    public required string OutputDirectory { get; init; }
    public required XamarinProjectLayout Layout { get; init; }
    public required string SolutionPath { get; init; }
    public List<XamarinProjectInfo> Projects { get; } = new();
    public List<MigrationFileEntry> Files { get; } = new();
    public List<XamarinMigrationGap> Gaps { get; } = new();
    public List<string> GapFiles { get; } = new();
    public List<string> Warnings { get; } = new();
    public string ReportPath { get; set; } = "";
    public string GapsDirectory => Path.Combine(OutputDirectory, "MigrationGaps");
}
