using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TalkDSL.Shared.Desktop;
using St2Native.Core.Migration.Xamarin;

namespace MigrationDashboard.ViewModels;

public sealed record ManifestRow(MigrationFileAction Action, string? SourcePath, string OutputPath, string? Note)
{
    public string ActionText => Action.ToString();
}

/// <summary>Xamarin.Forms → MAUI migration dashboard: source &amp; options, manifest, diff, gaps, build &amp; deploy, log.</summary>
public sealed partial class MigrationDashboardViewModel : ObservableObject
{
    private readonly IDashboardHost _host;
    private readonly IDeviceProvider _devices;
    private readonly IProcessRunner _processes;
    private readonly List<MigrationGapItem> _allGaps = new();
    private CancellationTokenSource? _deployCts;

    public MigrationDashboardViewModel(IDashboardHost host, IDeviceProvider? devices = null, IProcessRunner? processes = null)
    {
        _host = host;
        _devices = devices ?? new DeviceDiscoveryProvider();
        _processes = processes ?? new ProcessRunner();
        AppIr = new AppIrPanelViewModel(host, Log);
    }

    public AppIrPanelViewModel AppIr { get; }

    /// <summary>Selects the AppIr tab when a migration is handed over (set by the window).</summary>
    [ObservableProperty]
    private int _selectedTabIndex;

    public const int AppIrTabIndex = 5;

    private bool HasResult() => Result is not null;

    /// <summary>Next step after Xamarin → MAUI: take the migrated MAUI app into AppIr.</summary>
    [RelayCommand(CanExecute = nameof(HasResult))]
    private void ContinueInAppIr()
    {
        if (AppIr.UseMigratedMauiApp(Result!))
            SelectedTabIndex = AppIrTabIndex;
    }

    partial void OnResultChanged(XamarinMigrationResult? value) => ContinueInAppIrCommand.NotifyCanExecuteChanged();

    // Source & options

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MigrateCommand))]
    private string _sourceDirectory = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MigrateCommand), nameof(OpenExistingCommand))]
    private string _outputDirectory = "";

    [ObservableProperty]
    private bool _isMultiProject;

    [ObservableProperty]
    private XamarinMigrationResult? _result;

    [ObservableProperty]
    private string _summary = "Choose a Xamarin.Forms solution folder and an output folder, then Migrate.";

    public XamarinProjectLayout Layout => IsMultiProject ? XamarinProjectLayout.MultiProject : XamarinProjectLayout.SingleProject;

    private bool CanMigrate() => !string.IsNullOrWhiteSpace(SourceDirectory) && !string.IsNullOrWhiteSpace(OutputDirectory);

    [RelayCommand(CanExecute = nameof(CanMigrate))]
    private void Migrate()
    {
        Log($"Migrating {SourceDirectory} → {OutputDirectory} ({Layout})");
        try
        {
            ApplyResult(XamarinMigrator.Migrate(SourceDirectory, OutputDirectory, new XamarinMigrationOptions(Layout)));
        }
        catch (Exception ex) when (ex is InvalidOperationException or DirectoryNotFoundException or IOException or UnauthorizedAccessException)
        {
            Summary = "Migration failed: " + ex.Message;
            Log(Summary);
        }
    }

    private bool CanOpenExisting() => !string.IsNullOrWhiteSpace(OutputDirectory);

    /// <summary>Reopens an earlier migration in the output folder without re-migrating (keeps fixes made since).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenExisting))]
    private void OpenExisting() => TryOpenExisting();

    public bool TryOpenExisting()
    {
        try
        {
            var result = XamarinMigrator.LoadExisting(SourceDirectory, OutputDirectory);
            if (result is null)
            {
                Summary = $"No earlier migration ({XamarinMigrator.ReportFileName}) found in {OutputDirectory}.";
                Log(Summary);
                return false;
            }
            Log($"Opened existing migration {result.OutputDirectory}");
            ApplyResult(result);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Summary = "Could not open the existing migration: " + ex.Message;
            Log(Summary);
            return false;
        }
    }

    private void ApplyResult(XamarinMigrationResult result)
    {
        Result = result;
        ManifestRows.Clear();
        foreach (var f in result.Files)
            ManifestRows.Add(new ManifestRow(f.Action, f.SourcePath, f.OutputPath, f.Note));
        ReloadGaps();
        Summary = $"{result.AppName}: {result.Files.Count(f => f.Action == MigrationFileAction.Converted)} converted, "
                  + $"{result.Files.Count(f => f.Action == MigrationFileAction.Copied)} copied, "
                  + $"{result.Files.Count(f => f.Action == MigrationFileAction.ExcludedFromBuild)} excluded from build, "
                  + $"{GapSummary} gap(s). Output: {result.OutputDirectory}";
        Log(Summary);
        RefreshDeployTargets();
    }

    // Manifest & diff

    public ObservableCollection<ManifestRow> ManifestRows { get; } = new();

    [ObservableProperty]
    private ManifestRow? _selectedRow;

    [ObservableProperty]
    private string _diffText = "";

    partial void OnSelectedRowChanged(ManifestRow? value) => DiffText = BuildDiff(value);

    private string BuildDiff(ManifestRow? row)
    {
        if (row is null || Result is null)
            return "";
        var output = string.IsNullOrEmpty(row.OutputPath) ? null : Path.Combine(Result.OutputDirectory, row.OutputPath);
        var source = row.SourcePath is null ? null : Path.Combine(Result.SourceDirectory, row.SourcePath);
        switch (row.Action)
        {
            case MigrationFileAction.Skipped:
                return $"Not carried over: {row.SourcePath}\n{row.Note}";
            case MigrationFileAction.Added:
                return output is not null && File.Exists(output) ? $"New file: {row.OutputPath}\n\n{File.ReadAllText(output)}" : "";
            case MigrationFileAction.Copied:
            case MigrationFileAction.ExcludedFromBuild:
                return $"Copied unchanged: {row.SourcePath} → {row.OutputPath}" + (row.Note is null ? "" : $"\n{row.Note}");
            default:
                if (source is null || output is null || !File.Exists(source) || !File.Exists(output))
                    return "";
                return LineDiff.Unified(File.ReadAllText(source), File.ReadAllText(output), "Xamarin/" + row.SourcePath, "MAUI/" + row.OutputPath);
        }
    }

    // Migration gaps

    public ObservableCollection<MigrationGapItem> Gaps { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyWhatToDoCommand), nameof(CopyAgentPromptCommand), nameof(OpenGapFileCommand))]
    private MigrationGapItem? _selectedGap;

    [ObservableProperty]
    private bool _showResolved;

    [ObservableProperty]
    private string _gapSummary = "";

    partial void OnShowResolvedChanged(bool value) => ApplyGapFilter();

    [RelayCommand]
    public void ReloadGaps()
    {
        _allGaps.Clear();
        if (Result is not null && Directory.Exists(Result.GapsDirectory))
        {
            foreach (var file in Directory.GetFiles(Result.GapsDirectory, "*.md").OrderBy(f => f, StringComparer.Ordinal))
                _allGaps.Add(MigrationGapItem.Load(file));
        }
        ApplyGapFilter();
    }

    private void ApplyGapFilter()
    {
        var selected = SelectedGap?.FilePath;
        Gaps.Clear();
        foreach (var gap in _allGaps.Where(g => ShowResolved || !g.IsResolved))
            Gaps.Add(gap);
        SelectedGap = Gaps.FirstOrDefault(g => g.FilePath == selected);
        var resolved = _allGaps.Count(g => g.IsResolved);
        GapSummary = $"{_allGaps.Count - resolved} open, {resolved} resolved";
    }

    private bool HasSelectedGap() => SelectedGap is not null;

    [RelayCommand(CanExecute = nameof(HasSelectedGap))]
    private Task CopyWhatToDo() => _host.SetClipboardTextAsync(SelectedGap!.WhatToDo);

    [RelayCommand(CanExecute = nameof(HasSelectedGap))]
    private Task CopyAgentPrompt() => _host.SetClipboardTextAsync(SelectedGap!.AgentPrompt);

    [RelayCommand(CanExecute = nameof(HasSelectedGap))]
    private void OpenGapFile() => _host.OpenFile(SelectedGap!.FilePath);

    // Build & deploy

    public ObservableCollection<DeployTargetOs> DeployTargets { get; } = new();
    public ObservableCollection<DeployDevice> Devices { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeployCommand))]
    private DeployTargetOs? _selectedTarget;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeployCommand))]
    private DeployDevice? _selectedDevice;

    [ObservableProperty]
    private string _deployCommandLine = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeployCommand), nameof(CancelDeployCommand))]
    private bool _isDeploying;

    partial void OnSelectedTargetChanged(DeployTargetOs? value)
    {
        RefreshDevices();
        UpdateDeployCommandLine();
    }

    partial void OnSelectedDeviceChanged(DeployDevice? value) => UpdateDeployCommandLine();

    private void RefreshDeployTargets()
    {
        DeployTargets.Clear();
        if (Result is not null)
        {
            foreach (var t in MauiDeployCommand.SupportedTargets(Result))
                DeployTargets.Add(t);
        }
        SelectedTarget = DeployTargets.Count > 0 ? DeployTargets[0] : null;
    }

    [RelayCommand]
    private void RefreshDevices()
    {
        Devices.Clear();
        if (SelectedTarget is { } os)
        {
            foreach (var d in _devices.ListDevices(os))
                Devices.Add(d);
        }
        SelectedDevice = Devices.FirstOrDefault(d => d.IsOnline) ?? Devices.FirstOrDefault();
    }

    private void UpdateDeployCommandLine()
    {
        var project = Result is not null && SelectedTarget is { } os ? MauiDeployCommand.ProjectFor(Result, os) : null;
        DeployCommandLine = project is null || SelectedTarget is not { } target
            ? ""
            : "dotnet " + MauiDeployCommand.Arguments(target, project, SelectedDevice?.Id);
    }

    private bool CanDeploy() => !IsDeploying && Result is not null && SelectedTarget is not null && SelectedDevice is { IsOnline: true };

    [RelayCommand(CanExecute = nameof(CanDeploy))]
    private async Task Deploy()
    {
        var os = SelectedTarget!.Value;
        var project = MauiDeployCommand.ProjectFor(Result!, os);
        if (project is null)
        {
            Log($"No {os} project in the migrated output.");
            return;
        }

        var arguments = MauiDeployCommand.Arguments(os, project, SelectedDevice!.Id);
        Log("dotnet " + arguments);
        IsDeploying = true;
        _deployCts = new CancellationTokenSource();
        try
        {
            var exit = await _processes.RunAsync("dotnet", arguments, Result!.OutputDirectory,
                line => _host.Post(() => Log(line)), _deployCts.Token);
            Log(exit == 0 ? $"Deploy to {SelectedDevice.DisplayName} finished." : $"Deploy failed (exit code {exit}).");
        }
        catch (OperationCanceledException)
        {
            Log("Deploy cancelled.");
        }
        finally
        {
            IsDeploying = false;
            _deployCts.Dispose();
            _deployCts = null;
        }
    }

    private bool CanCancelDeploy() => IsDeploying;

    [RelayCommand(CanExecute = nameof(CanCancelDeploy))]
    private void CancelDeploy() => _deployCts?.Cancel();

    // Log

    public ObservableCollection<string> LogLines { get; } = new();

    public event EventHandler<string>? LogAppended;

    private void Log(string line)
    {
        LogLines.Add(line);
        LogAppended?.Invoke(this, line);
    }
}
