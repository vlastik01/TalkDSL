using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TalkDSL.Studio.Deploy;
using TalkDSL.Shared.Desktop;
using St2Native.Core.Ast;
using St2Native.Core.Emitters;
using St2Native.Core.Interpreter;
using St2Native.Core.Migration.Maui;
using St2Native.Core.Project;
using St2Native.Core.Workspace;

namespace TalkDSL.Studio.ViewModels;

public sealed record DebugSourceLine(
    int LineNumber,
    string Marker,
    string Text,
    bool IsCurrentLine,
    IBrush RowBackground,
    IBrush TextForeground,
    bool IsBreakpoint = false,
    string ClassName = "",
    string Selector = "",
    bool IsClassSide = false,
    int MethodLine = 0);

public sealed record ClassHierarchyItem(
    string Name,
    string DisplayName,
    int Depth,
    Thickness IndentMargin,
    string TreePrefix,
    bool IsInCurrentPackage,
    FontStyle LabelFontStyle,
    IBrush LabelForeground,
    ClassNode? ClassNode,
    BuiltInClassSpec? BuiltInSpec = null);

public sealed record MigrationGapItem(
    string Title,
    string FilePath,
    string FullMarkdown,
    string SuggestedSmalltalk,
    string AgentPrompt);

public sealed record HostParityGapItem(
    string Title,
    string Detail,
    string WhatToFix);

public partial class SystemBrowserViewModel : ObservableObject
{
    public const int VisualDesignerTabIndex = 1;
    public const int DebuggerTabIndex = 8;
    public const int MigrationGapsTabIndex = 9;
    public const int HostParityTabIndex = 10;
    public const int TranscriptTabIndex = 11;
    public const string AllProtocolsLabel = "-- all --";
    public const string AllPackagesLabel = "-- all --";
    private const int MaxTraceEntries = 500;

    private static readonly IBrush NormalLineBg = Brushes.Transparent;
    private static readonly IBrush ActiveLineBg = new SolidColorBrush(Color.Parse("#313244"));
    private static readonly IBrush BreakpointLineBg = new SolidColorBrush(Color.Parse("#4A2030"));
    private static readonly IBrush NormalLineFg = new SolidColorBrush(Color.Parse("#CDD6F4"));
    private static readonly IBrush ActiveLineFg = new SolidColorBrush(Color.Parse("#F9E2AF"));
    private static readonly IBrush ExternalClassFg = new SolidColorBrush(Color.Parse("#7F849C"));
    private static readonly IBrush BuiltInUiClassFg = new SolidColorBrush(Color.Parse("#89DCEB"));

    public SmalltalkWorkspace Workspace { get; }
    public VisualDesignerViewModel Designer { get; }

    public ObservableCollection<string> ProjectOptions { get; } = new();
    public ObservableCollection<string> Packages { get; } = new();
    public ObservableCollection<ClassNode> Classes { get; } = new();
    public ObservableCollection<ClassHierarchyItem> ClassHierarchy { get; } = new();
    public ObservableCollection<string> Protocols { get; } = new();
    public ObservableCollection<MethodNode> Methods { get; } = new();
    public ObservableCollection<ExtractionDiagnostic> ExtractionDiagnostics { get; } = new();

    public ObservableCollection<DebugFrameSnapshot> CallStack { get; } = new();
    public ObservableCollection<DebugVariableItem> FrameVariables { get; } = new();
    public ObservableCollection<DebugSourceLine> FrameSourceLines { get; } = new();
    public ObservableCollection<string> ActiveBreakpoints { get; } = new();
    public ObservableCollection<string> TraceEntries { get; } = new();
    public ObservableCollection<MigrationGapItem> MigrationGaps { get; } = new();
    public ObservableCollection<HostParityGapItem> HostParityGaps { get; } = new();

    /// <summary>Raised when the UI should copy text to the system clipboard.</summary>
    public event Action<string>? CopyToClipboardRequested;

    [ObservableProperty] private string? selectedProjectOption;
    [ObservableProperty] private string? selectedPackage;
    [ObservableProperty] private ClassHierarchyItem? selectedClassItem;
    [ObservableProperty] private ClassNode? selectedClass;
    [ObservableProperty] private bool isClassSide;
    [ObservableProperty] private bool showBuiltInClasses = true;
    [ObservableProperty] private string? selectedProtocol;
    [ObservableProperty] private MethodNode? selectedMethod;

    private enum SourceEditorMode
    {
        ViewOrEdit,
        NewClass,
        NewMethod
    }

    private SourceEditorMode _editorMode = SourceEditorMode.ViewOrEdit;
    private string? _newClassTargetPackage;
    private bool _suppressEditorRefresh;
    private string _syncedEditorText = "";
    private readonly Dictionary<(string ClassName, bool IsClassSide), HashSet<string>> _customProtocols = new();

    [ObservableProperty] private string editorText = string.Empty;
    [ObservableProperty] private string editorContextLabel = string.Empty;
    [ObservableProperty] private bool isCreatingNewItem;
    [ObservableProperty] private bool isAddingProtocol;
    [ObservableProperty] private string newProtocolName = string.Empty;
    [ObservableProperty] private string workspacePlaygroundText =
        "\"Click 'Debug It (Ctrl+D / Cmd+D)' to step line-by-line, or highlight one line and press 'Print It (Ctrl+P / Cmd+P)'\"\n" +
        "| total app model |\n" +
        "total := PricingEngine calculateTotalFor: 100 taxRate: 0.08.\n" +
        "Transcript showCr: 'Pricing total: ', total asString.\n" +
        "app := CounterApp new.\n" +
        "model := app init.\n" +
        "Transcript showCr: 'Before: ', (model at: #count) asString.\n" +
        "model := app update: #increment model: model.\n" +
        "Transcript showCr: 'After: ', (model at: #count) asString.\n" +
        "model";

    [ObservableProperty] private string swiftPreview = string.Empty;
    [ObservableProperty] private string kotlinPreview = string.Empty;
    [ObservableProperty] private string csharpPreview = string.Empty;
    [ObservableProperty] private string csharpDesktopPreview = string.Empty;
    [ObservableProperty] private string extractionSummary = string.Empty;
    [ObservableProperty] private string statusMessage = "Ready";

    [ObservableProperty] private int selectedTabIndex;
    [ObservableProperty] private bool isDebuggerPaused;
    [ObservableProperty] private string debuggerStatusText =
        "Idle — toggle a Breakpoint on a method, add 'self halt.', or click 'Debug It' (Ctrl+D / Cmd+D).";
    [ObservableProperty] private string currentDebugStatement = string.Empty;
    [ObservableProperty] private string selectedFrameSource = string.Empty;
    [ObservableProperty] private DebugFrameSnapshot? selectedCallFrame;
    [ObservableProperty] private string? selectedBreakpoint;
    [ObservableProperty] private string breakpointButtonLabel = "○ Breakpoint";
    [ObservableProperty] private string debugEvalInput = "self";
    [ObservableProperty] private string debugEvalResult = string.Empty;
    [ObservableProperty] private bool isTraceEnabled;
    [ObservableProperty] private string transcriptText = string.Empty;
    [ObservableProperty] private MigrationGapItem? selectedMigrationGap;
    [ObservableProperty] private string migrationGapsStatus = "No MigrationGaps/ folder in this workspace.";
    [ObservableProperty] private bool showResolvedMigrationGaps;
    [ObservableProperty] private HostParityGapItem? selectedHostParityGap;
    [ObservableProperty] private string hostParityGapsStatus = "Host parity has not been checked.";
    [ObservableProperty] private string hostParityTabHeader = "Host Gaps";

    public ObservableCollection<string> DeployOsOptions { get; } = new() { "Android", "iOS", "Mac", "Windows" };
    public ObservableCollection<string> EmissionModeOptions { get; } = new()
    {
        "Existing (source maps)",
        "Pure Native (Clean)",
        "Release (Msg objects)",
        "Standalone — MVU",
        "Standalone — ViewModel / StateFlow",
        "Standalone — UDF reducer",
        "NativeUI — MVU",
        "NativeUI — ViewModel / StateFlow",
        "NativeUI — UDF reducer"
    };
    public ObservableCollection<DeployDevice> DeployDevices { get; } = new();
    private readonly Dictionary<DeployTargetOs, string> _lastDeviceByOs = new();
    private CancellationTokenSource? _deployCts;

    [ObservableProperty] private string? selectedDeployOs = "Android";
    [ObservableProperty] private string? selectedEmissionModeOption = "Existing (source maps)";
    [ObservableProperty] private DeployDevice? selectedDeployDevice;
    [ObservableProperty] private bool isDeployBusy;
    [ObservableProperty] private bool canDeployControls = true;
    [ObservableProperty] private string deployStatusText = "";

    partial void OnIsDeployBusyChanged(bool value) => CanDeployControls = !value;

    public event Action? DebuggerActivated;

    /// <summary>Line breakpoints for the method open in the source editor changed.</summary>
    public event Action? EditorBreakpointsChanged;

    public SystemBrowserViewModel(SmalltalkWorkspace workspace)
    {
        Workspace = workspace;
        Designer = new VisualDesignerViewModel(this);
        AttachDebugger();
        RefreshProjectsAndPackages();
        RefreshPreviews();
        Designer.SyncFromWorkspace();
        RefreshDeployDevices();
        LoadMigrationGaps();
        LoadHostParityGaps();
    }

    public void LoadMigrationGaps(bool announce = false)
    {
        var keepPath = SelectedMigrationGap?.FilePath;
        MigrationGaps.Clear();
        SelectedMigrationGap = null;
        var root = Workspace.ProjectRoot;
        var gapsDir = Path.Combine(root, "MigrationGaps");
        if (!Directory.Exists(gapsDir))
        {
            MigrationGapsStatus = "No MigrationGaps/ folder — re-import MAUI or open a migrated workspace.";
            if (announce)
                StatusMessage = MigrationGapsStatus;
            return;
        }

        var total = 0;
        var hiddenResolved = 0;
        foreach (var path in Directory.EnumerateFiles(gapsDir, "*.md").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var md = File.ReadAllText(path);
                total++;
                // Shared with remigrate: MigrationGaps Status: Resolved (see MauiResolvedGapStore).
                var resolved = MauiResolvedGapStore.IsResolvedMarkdown(md);
                if (resolved && !ShowResolvedMigrationGaps)
                {
                    hiddenResolved++;
                    continue;
                }

                var title = Path.GetFileNameWithoutExtension(path);
                if (resolved)
                    title += " (resolved)";

                MigrationGaps.Add(new MigrationGapItem(
                    Title: title,
                    FilePath: path,
                    FullMarkdown: md,
                    SuggestedSmalltalk: ExtractMarkdownFence(md, "smalltalk") ?? ExtractSection(md, "Suggested Smalltalk"),
                    AgentPrompt: ExtractMarkdownFenceAfterHeading(md, "Agent prompt") ?? ExtractSection(md, "Agent prompt")));
            }
            catch (Exception ex)
            {
                MigrationGapsStatus = $"Failed to read gap file: {ex.Message}";
            }
        }

        if (total == 0)
            MigrationGapsStatus = $"MigrationGaps/ is empty ({gapsDir}).";
        else if (MigrationGaps.Count == 0 && hiddenResolved > 0)
            MigrationGapsStatus = $"All {hiddenResolved} gap(s) resolved — enable “Show resolved” to list them ({gapsDir}).";
        else if (hiddenResolved > 0)
            MigrationGapsStatus = $"{MigrationGaps.Count} open gap(s), {hiddenResolved} resolved hidden ({gapsDir}).";
        else
            MigrationGapsStatus = $"{MigrationGaps.Count} gap suggestion(s) in {gapsDir}.";

        if (announce)
            MigrationGapsStatus += $" Reloaded {DateTime.Now:HH:mm:ss}.";

        SelectedMigrationGap = keepPath is null
            ? MigrationGaps.FirstOrDefault()
            : MigrationGaps.FirstOrDefault(g => string.Equals(g.FilePath, keepPath, StringComparison.OrdinalIgnoreCase))
              ?? MigrationGaps.FirstOrDefault();

        if (announce)
            StatusMessage = $"Reloaded migration gaps: {MigrationGapsStatus}";
    }

    partial void OnShowResolvedMigrationGapsChanged(bool value) => LoadMigrationGaps();

    public void RefreshMigrationGapsFromUi() => LoadMigrationGaps(announce: true);

    [RelayCommand]
    private void RefreshMigrationGaps() => RefreshMigrationGapsFromUi();

    public void LoadHostParityGaps(bool announce = false)
    {
        var keepTitle = SelectedHostParityGap?.Title;
        HostParityGaps.Clear();
        SelectedHostParityGap = null;
        var repo = HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory)
            ?? HostParityReport.TryFindRepoRoot(Workspace.ProjectRoot);
        if (repo is null)
        {
            HostParityGapsStatus = "TalkDSL repo not found — cannot compare Live with the Swift and Kotlin emitters.";
            HostParityTabHeader = "Host Gaps";
            if (announce)
                StatusMessage = HostParityGapsStatus;
            return;
        }

        foreach (var row in HostParityReport.Evaluate(repo).Where(r => r.IsGap))
        {
            var missing = new List<string>();
            if (!row.Swift)
                missing.Add("Swift");
            if (!row.Kotlin)
                missing.Add("Kotlin");
            HostParityGaps.Add(new HostParityGapItem(
                $"{row.Subject} — {string.Join(", ", missing)}",
                HostParityReport.Format([row]),
                row.WhatToFix));
        }

        HostParityTabHeader = HostParityGaps.Count == 0
            ? "Host Gaps"
            : $"Host Gaps ({HostParityGaps.Count})";
        HostParityGapsStatus = HostParityGaps.Count == 0
            ? $"No host parity gaps. Live, Swift, and Kotlin match ({repo})."
            : $"{HostParityGaps.Count} host gap(s). Live has these; the named emitters do not ({repo}).";
        if (announce)
            HostParityGapsStatus += $" Reloaded {DateTime.Now:HH:mm:ss}.";
        SelectedHostParityGap = keepTitle is null
            ? HostParityGaps.FirstOrDefault()
            : HostParityGaps.FirstOrDefault(g => g.Title == keepTitle)
              ?? HostParityGaps.FirstOrDefault();
        if (announce)
            StatusMessage = $"Reloaded host gaps: {HostParityGapsStatus}";
    }

    public void RefreshHostParityGapsFromUi() => LoadHostParityGaps(announce: true);

    [RelayCommand]
    private void RefreshHostParityGaps() => RefreshHostParityGapsFromUi();

    [RelayCommand]
    private void CopyHostParityFix()
    {
        if (SelectedHostParityGap is null || string.IsNullOrWhiteSpace(SelectedHostParityGap.WhatToFix))
        {
            StatusMessage = "No host gap selected.";
            return;
        }

        CopyToClipboardRequested?.Invoke(SelectedHostParityGap.WhatToFix);
        StatusMessage = $"Copied fix notes for '{SelectedHostParityGap.Title}'.";
    }

    [RelayCommand]
    private void CopyMigrationGapSmalltalk()
    {
        if (SelectedMigrationGap is null || string.IsNullOrWhiteSpace(SelectedMigrationGap.SuggestedSmalltalk))
        {
            StatusMessage = "No suggested Smalltalk to copy.";
            return;
        }
        CopyToClipboardRequested?.Invoke(SelectedMigrationGap.SuggestedSmalltalk);
        StatusMessage = $"Copied Smalltalk stub for '{SelectedMigrationGap.Title}'.";
    }

    [RelayCommand]
    private void CopyMigrationGapAgentPrompt()
    {
        if (SelectedMigrationGap is null || string.IsNullOrWhiteSpace(SelectedMigrationGap.AgentPrompt))
        {
            StatusMessage = "No agent prompt to copy.";
            return;
        }
        CopyToClipboardRequested?.Invoke(SelectedMigrationGap.AgentPrompt);
        StatusMessage = $"Copied agent prompt for '{SelectedMigrationGap.Title}'.";
    }

    [RelayCommand]
    private void OpenMigrationGapFile()
    {
        if (SelectedMigrationGap is null || !File.Exists(SelectedMigrationGap.FilePath))
        {
            StatusMessage = "No gap file to open.";
            return;
        }
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = SelectedMigrationGap.FilePath,
                UseShellExecute = true
            });
            StatusMessage = $"Opened {SelectedMigrationGap.FilePath}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Could not open gap file: {ex.Message}";
        }
    }

    private static string? ExtractMarkdownFence(string md, string language)
    {
        var marker = "```" + language;
        var start = md.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        start = md.IndexOf('\n', start);
        if (start < 0) return null;
        start++;
        var end = md.IndexOf("```", start, StringComparison.Ordinal);
        if (end < 0) return null;
        return md[start..end].Trim();
    }

    private static string? ExtractMarkdownFenceAfterHeading(string md, string headingContains)
    {
        var headingIdx = md.IndexOf(headingContains, StringComparison.OrdinalIgnoreCase);
        if (headingIdx < 0) return null;
        var fence = md.IndexOf("```", headingIdx, StringComparison.Ordinal);
        if (fence < 0) return null;
        var start = md.IndexOf('\n', fence);
        if (start < 0) return null;
        start++;
        var end = md.IndexOf("```", start, StringComparison.Ordinal);
        if (end < 0) return null;
        return md[start..end].Trim();
    }

    private static string ExtractSection(string md, string headingContains)
    {
        var headingIdx = md.IndexOf(headingContains, StringComparison.OrdinalIgnoreCase);
        if (headingIdx < 0) return string.Empty;
        var start = md.IndexOf('\n', headingIdx);
        if (start < 0) return string.Empty;
        start++;
        var next = md.IndexOf("\n## ", start, StringComparison.Ordinal);
        var body = next < 0 ? md[start..] : md[start..next];
        return body.Replace("```smalltalk", "").Replace("```", "").Trim();
    }

    partial void OnSelectedDeployOsChanged(string? value)
    {
        RefreshDeployDevices();
    }

    partial void OnSelectedEmissionModeOptionChanged(string? value)
    {
        Workspace.EmissionMode = value switch
        {
            not null when value.StartsWith("Pure Native", StringComparison.Ordinal) => NativeEmissionMode.PureNative,
            not null when value.StartsWith("Release", StringComparison.Ordinal) => NativeEmissionMode.Release,
            not null when value.StartsWith("Standalone", StringComparison.Ordinal) => NativeEmissionMode.Standalone,
            not null when value.StartsWith("NativeUI", StringComparison.Ordinal) => NativeEmissionMode.NativeUi,
            not null when value.StartsWith("Native Compose", StringComparison.Ordinal) => NativeEmissionMode.NativeUi,
            _ => NativeEmissionMode.Existing
        };
        Workspace.StandaloneArchitecture = value switch
        {
            not null when value.Contains("ViewModel", StringComparison.Ordinal) => StandaloneArchitecture.ViewModel,
            not null when value.Contains("UDF", StringComparison.Ordinal) => StandaloneArchitecture.UdfReducer,
            _ => StandaloneArchitecture.Mvu
        };
        RefreshPreviews();
        StatusMessage = Workspace.EmissionMode == NativeEmissionMode.Standalone
            ? $"Emission mode: Standalone / {Workspace.StandaloneArchitecture}"
            : Workspace.EmissionMode is NativeEmissionMode.NativeUi or NativeEmissionMode.NativeCompose
                ? $"Emission mode: NativeUI / {Workspace.StandaloneArchitecture}"
                : $"Emission mode: {Workspace.EmissionMode}";
    }

    [RelayCommand]
    public void RefreshDeployDevices()
    {
        var os = DeployTargetOsExtensions.ParseDisplayName(SelectedDeployOs) ?? DeployTargetOs.Android;
        var keepId = SelectedDeployDevice?.Id;
        DeployDevices.Clear();
        IReadOnlyList<DeployDevice> found;
        try
        {
            found = DeviceDiscovery.ListDevices(os);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Device discovery failed: {ex.Message}";
            SelectedDeployDevice = null;
            return;
        }

        foreach (var d in found)
            DeployDevices.Add(d);

        DeployDevice? pick = null;
        if (!string.IsNullOrEmpty(keepId))
            pick = DeployDevices.FirstOrDefault(d => d.Id == keepId);
        if (pick is null && _lastDeviceByOs.TryGetValue(os, out var lastId))
            pick = DeployDevices.FirstOrDefault(d => d.Id == lastId && d.IsOnline);
        pick ??= DeployDevices.Count == 1 && DeployDevices[0].IsOnline ? DeployDevices[0] : null;
        pick ??= DeployDevices.FirstOrDefault(d => d.IsOnline);
        SelectedDeployDevice = pick;

        StatusMessage = DeployDevices.Count == 0
            ? os switch
            {
                DeployTargetOs.Android => "No Android devices. Enable USB debugging and connect a phone.",
                DeployTargetOs.iOS => "No iOS devices. Pair an iPhone in Xcode / Finder.",
                DeployTargetOs.Mac => "Mac deploy is only available when running on macOS.",
                DeployTargetOs.Windows => "Windows deploy is only available when running on Windows.",
                _ => "No devices found."
            }
            : $"Found {DeployDevices.Count} {os.ToDisplayName()} device(s).";
    }

    [RelayCommand]
    public async Task DeployToSelectedDeviceAsync()
    {
        if (IsDeployBusy) return;
        var os = DeployTargetOsExtensions.ParseDisplayName(SelectedDeployOs);
        if (os is null)
        {
            StatusMessage = "Pick a target OS.";
            return;
        }

        RefreshDeployDevices();
        var device = SelectedDeployDevice;
        if (device is null || !device.IsOnline)
        {
            StatusMessage = DeployDevices.Count == 0
                ? $"No online {os.Value.ToDisplayName()} device. Connect one and Refresh."
                : "Pick a connected device, then Deploy.";
            return;
        }

        if (!string.IsNullOrWhiteSpace(device.UnavailableReason))
        {
            StatusMessage = device.UnavailableReason;
            DeployStatusText = "Deploy blocked.";
            return;
        }

        _lastDeviceByOs[os.Value] = device.Id;
        IsDeployBusy = true;
        DeployStatusText = "Deploying…";
        StatusMessage = $"Deploying to {device.DisplayName} ({os.Value.ToDisplayName()})…";
        _deployCts?.Cancel();
        _deployCts = new CancellationTokenSource();
        var ct = _deployCts.Token;
        var progress = new Progress<string>(msg => PostUi(() =>
        {
            DeployStatusText = msg;
            StatusMessage = msg;
        }));

        try
        {
            var result = await NativeDeployer.DeployAsync(Workspace, os.Value, device, progress, ct)
                .ConfigureAwait(true);
            PostUi(() =>
            {
                StatusMessage = result.Message;
                DeployStatusText = result.Succeeded ? "Deploy succeeded." : "Deploy failed.";
                if (!string.IsNullOrWhiteSpace(result.Log))
                    Workspace.Interpreter.Debugger.WriteTranscript(
                        result.Log.EndsWith('\n') ? result.Log : result.Log + "\n");
                RefreshPreviews();
            });
        }
        catch (Exception ex)
        {
            PostUi(() =>
            {
                StatusMessage = $"Deploy error: {ex.Message}";
                DeployStatusText = "Deploy failed.";
            });
        }
        finally
        {
            PostUi(() => IsDeployBusy = false);
        }
    }

    public void NotifyExecutionIdle(string? status = null) => PostUi(() =>
    {
        if (IsDebuggerPaused) return;
        DebuggerStatusText = status ?? "Idle — toggle a Breakpoint, add 'self halt.', or click 'Debug It' (Ctrl+D / Cmd+D).";
    });

    private void AttachDebugger()
    {
        var dbg = Workspace.Interpreter.Debugger;
        dbg.IsInteractiveAttached = true;
        dbg.WaitForResume = WaitForDebuggerResume;

        dbg.Paused += snapshot => PostUi(() =>
        {
            IsDebuggerPaused = true;
            var top = snapshot.CallStack.FirstOrDefault();
            var stepInfo = top is not null && top.TotalStatements > 0
                ? $" [step {top.StatementIndex + 1}/{top.TotalStatements}]"
                : string.Empty;
            DebuggerStatusText = $"PAUSED [{snapshot.Reason}] at {snapshot.LocationDisplay}{stepInfo}";
            CurrentDebugStatement = snapshot.CurrentStatement;
            StatusMessage = $"Debugger paused ({snapshot.Reason}) at {snapshot.LocationDisplay}{stepInfo}";

            CallStack.Clear();
            foreach (var frame in snapshot.CallStack)
                CallStack.Add(frame);

            SelectedCallFrame = CallStack.FirstOrDefault();
            SelectedTabIndex = DebuggerTabIndex;
            DebuggerActivated?.Invoke();
        });

        dbg.Resumed += () => PostUi(() =>
        {
            IsDebuggerPaused = false;
            DebuggerStatusText = "Running...";
            CurrentDebugStatement = string.Empty;
            CallStack.Clear();
            FrameVariables.Clear();
            FrameSourceLines.Clear();
            SelectedFrameSource = string.Empty;
            DebugEvalResult = string.Empty;
        });

        dbg.TranscriptWritten += text => PostUi(() =>
        {
            TranscriptText += text;
        });

        dbg.TranscriptCleared += () => PostUi(() =>
        {
            TranscriptText = string.Empty;
        });

        dbg.TraceLogged += entry => PostUi(() =>
        {
            TraceEntries.Add(entry);
            while (TraceEntries.Count > MaxTraceEntries)
                TraceEntries.RemoveAt(0);
        });

        dbg.BreakpointsChanged += () => PostUi(RefreshBreakpoints);
    }

    /// <summary>
    /// <c>self halt</c> in the Live app runs on the UI thread. Waiting on that
    /// thread freezes both windows, so the Debugger tab never appears. A nested
    /// dispatcher frame keeps painting and accepts Continue / Step while paused.
    /// </summary>
    private static void WaitForDebuggerResume(ManualResetEventSlim gate, CancellationToken token)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            gate.Wait(token);
            return;
        }

        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += (_, _) =>
        {
            if (gate.IsSet || token.IsCancellationRequested)
                frame.Continue = false;
        };
        timer.Start();
        try
        {
            using (token.Register(() => Dispatcher.UIThread.Post(() => frame.Continue = false)))
                Dispatcher.UIThread.PushFrame(frame);
        }
        finally
        {
            timer.Stop();
        }

        if (token.IsCancellationRequested)
            throw new OperationCanceledException(token);
    }

    private static void PostUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
            action();
        else
            Dispatcher.UIThread.Post(action);
    }

    partial void OnIsTraceEnabledChanged(bool value)
    {
        Workspace.Interpreter.Debugger.TraceEnabled = value;
        StatusMessage = value ? "Execution trace enabled (see Transcript & Trace tab)." : "Execution trace disabled.";
    }

    partial void OnSelectedCallFrameChanged(DebugFrameSnapshot? value)
    {
        FrameVariables.Clear();
        FrameSourceLines.Clear();
        if (value is null)
        {
            SelectedFrameSource = string.Empty;
            return;
        }

        foreach (var v in value.Variables)
            FrameVariables.Add(v);

        var source = string.IsNullOrWhiteSpace(value.MethodSource)
            ? value.CurrentStatement
            : value.MethodSource;
        SelectedFrameSource = source;
        CurrentDebugStatement = value.CurrentStatement;

        foreach (var line in BuildSourceLines(source, value))
            FrameSourceLines.Add(line);
    }

    private List<DebugSourceLine> BuildSourceLines(string source, DebugFrameSnapshot frame)
    {
        var rawLines = source.Replace("\r\n", "\n").Split('\n');
        var matchedIndex = frame.CurrentSourceLine > 0
            ? frame.CurrentSourceLine - 1
            : SmalltalkDebugger.FindStatementLine(source, frame.CurrentStatement) - 1;

        var breakpointLines = new HashSet<int>();
        if (!string.IsNullOrEmpty(frame.ClassName))
        {
            var methodKey = SmalltalkDebugger.MakeBreakpointKey(frame.ClassName, frame.Selector, frame.IsClassSide);
            foreach (var bp in Workspace.Interpreter.Debugger.GetBreakpoints())
            {
                var line = SmalltalkDebugger.LineNumberOfBreakpoint(methodKey, bp);
                if (line > 0)
                    breakpointLines.Add(line);
                else if (bp == methodKey)
                    breakpointLines.Add(1);
            }
        }

        int lineOffset = frame.StartLine > 0 ? frame.StartLine : 1;
        var result = new List<DebugSourceLine>(rawLines.Length);
        for (int i = 0; i < rawLines.Length; i++)
        {
            bool isActive = i == matchedIndex;
            int methodLine = i + 1;
            bool isBreakpoint = breakpointLines.Contains(methodLine);
            result.Add(new DebugSourceLine(
                LineNumber: lineOffset + i,
                Marker: isActive ? "▶" : (isBreakpoint ? "●" : " "),
                Text: rawLines[i],
                IsCurrentLine: isActive,
                RowBackground: isActive
                    ? ActiveLineBg
                    : (isBreakpoint ? BreakpointLineBg : NormalLineBg),
                TextForeground: isActive ? ActiveLineFg : NormalLineFg,
                IsBreakpoint: isBreakpoint,
                ClassName: frame.ClassName,
                Selector: frame.Selector,
                IsClassSide: frame.IsClassSide,
                MethodLine: methodLine));
        }
        return result;
    }

    public void RefreshBreakpoints()
    {
        ActiveBreakpoints.Clear();
        foreach (var bp in Workspace.Interpreter.Debugger.GetBreakpoints())
            ActiveBreakpoints.Add(bp);
        UpdateBreakpointButtonLabel();
        if (SelectedCallFrame is not null)
        {
            FrameSourceLines.Clear();
            var source = string.IsNullOrWhiteSpace(SelectedCallFrame.MethodSource)
                ? SelectedCallFrame.CurrentStatement
                : SelectedCallFrame.MethodSource;
            foreach (var line in BuildSourceLines(source, SelectedCallFrame))
                FrameSourceLines.Add(line);
        }
    }

    private void UpdateBreakpointButtonLabel()
    {
        if (SelectedMethod is null)
        {
            BreakpointButtonLabel = "○ Breakpoint";
            EditorBreakpointsChanged?.Invoke();
            return;
        }

        var key = SmalltalkDebugger.MakeBreakpointKey(
            SelectedMethod.ClassName,
            SelectedMethod.Selector,
            SelectedMethod.IsClassSide);

        BreakpointButtonLabel = Workspace.Interpreter.Debugger.HasBreakpoint(key)
            ? "● Breakpoint"
            : "○ Breakpoint";
        EditorBreakpointsChanged?.Invoke();
    }

    public IReadOnlyList<int> BreakpointLinesForSelectedMethod()
    {
        if (SelectedMethod is null || SelectedMethod.FilePath == "<built-in>")
            return Array.Empty<int>();

        var methodKey = SmalltalkDebugger.MakeBreakpointKey(
            SelectedMethod.ClassName,
            SelectedMethod.Selector,
            SelectedMethod.IsClassSide);
        var lines = new List<int>();
        foreach (var bp in Workspace.Interpreter.Debugger.GetBreakpoints())
        {
            var line = SmalltalkDebugger.LineNumberOfBreakpoint(methodKey, bp);
            if (line > 0)
                lines.Add(line);
        }
        return lines;
    }

    public void ToggleLineBreakpoint(int methodLine)
    {
        if (SelectedMethod is null)
        {
            ToggleLineBreakpoint(string.Empty, string.Empty, false, methodLine);
            return;
        }

        ToggleLineBreakpoint(
            SelectedMethod.ClassName,
            SelectedMethod.Selector,
            SelectedMethod.IsClassSide,
            methodLine,
            SelectedMethod.FilePath == "<built-in>");
    }

    public void ToggleLineBreakpoint(string className, string selector, bool isClassSide, int methodLine, bool builtIn = false)
    {
        if (methodLine < 1 || string.IsNullOrEmpty(className) || string.IsNullOrEmpty(selector))
        {
            StatusMessage = "Click a line inside a method to set a breakpoint.";
            return;
        }

        if (builtIn)
        {
            StatusMessage = $"Built-in method '{className}>>{selector}' cannot have breakpoints.";
            return;
        }

        var key = SmalltalkDebugger.MakeLineBreakpointKey(className, selector, isClassSide, methodLine);
        var added = Workspace.Interpreter.Debugger.ToggleBreakpoint(key);
        StatusMessage = added
            ? $"Breakpoint set on {key}."
            : $"Breakpoint removed from {key}.";
    }

    public void RefreshProjectsAndPackages(
        string? preferredClassName = null,
        bool keepClassDefinitionMode = false,
        string? preferredProtocol = null,
        string? preferredSelector = null)
    {
        var prevProject = SelectedProjectOption;
        var prevPkg = SelectedPackage;
        var prevClassName = preferredClassName ?? SelectedClassItem?.Name ?? SelectedClass?.Name;
        var prevProtocol = preferredProtocol ?? SelectedProtocol;
        var prevSelector = keepClassDefinitionMode ? null : (preferredSelector ?? SelectedMethod?.Selector);

        ProjectOptions.Clear();
        ProjectOptions.Add("All Workspace Classes (No Extraction)");
        foreach (var proj in Workspace.DiscoveredProjects)
        {
            ProjectOptions.Add($"{proj.Name} ({proj.ProjectClassName})");
        }

        if (!string.IsNullOrEmpty(prevProject) && ProjectOptions.Contains(prevProject))
            SelectedProjectOption = prevProject;
        else if (Workspace.ActiveProject is not null)
            SelectedProjectOption = $"{Workspace.ActiveProject.Name} ({Workspace.ActiveProject.ProjectClassName})";
        else
            SelectedProjectOption = ProjectOptions.FirstOrDefault();

        Packages.Clear();
        var workspacePackages = Workspace.Classes
            .Select(c => c.PackageName)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();

        foreach (var pkg in workspacePackages)
            Packages.Add(pkg);

        foreach (var builtInPkg in BuiltInClassCatalog.BuiltInPackages)
        {
            if (!Packages.Contains(builtInPkg))
                Packages.Add(builtInPkg);
        }

        Packages.Add(AllPackagesLabel);

        var targetPkg = !string.IsNullOrEmpty(prevPkg) && Packages.Contains(prevPkg)
            ? prevPkg
            : (workspacePackages.FirstOrDefault() ?? Packages.FirstOrDefault());
        SelectedPackage = null;
        SelectedPackage = targetPkg;

        if (!string.IsNullOrEmpty(prevClassName))
        {
            var matchedItem = ClassHierarchy.FirstOrDefault(i => i.Name == prevClassName);
            if (matchedItem is not null)
                SelectedClassItem = matchedItem;
        }

        if (!string.IsNullOrEmpty(prevProtocol) && Protocols.Contains(prevProtocol))
            SelectedProtocol = prevProtocol;

        if (!string.IsNullOrEmpty(prevSelector))
        {
            var matchedMethod = Methods.FirstOrDefault(m => m.Selector == prevSelector);
            if (matchedMethod is not null)
                SelectedMethod = matchedMethod;
        }
        else if (SelectedClassItem is not null)
        {
            SelectedMethod = null;
            LoadClassDefinitionIntoEditor();
        }
    }

    partial void OnSelectedProjectOptionChanged(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.StartsWith("All Workspace"))
        {
            Workspace.ActiveProject = null;
        }
        else
        {
            Workspace.ActiveProject = Workspace.DiscoveredProjects
                .FirstOrDefault(p => value.StartsWith($"{p.Name} ("));
        }

        Workspace.RefreshResolvedProject();
        RefreshPreviews();
    }

    partial void OnSelectedPackageChanged(string? value)
        => RebuildClassHierarchy(preferredClassName: null);

    partial void OnShowBuiltInClassesChanged(bool value)
        => RebuildClassHierarchy(preferredClassName: SelectedClassItem?.Name ?? SelectedClass?.Name);

    private void RebuildClassHierarchy(string? preferredClassName)
    {
        ExitCreationMode();
        IsAddingProtocol = false;
        Classes.Clear();
        ClassHierarchy.Clear();
        var value = SelectedPackage;
        if (string.IsNullOrEmpty(value))
        {
            SelectedClassItem = null;
            SelectedClass = null;
            return;
        }

        List<ClassNode> packageClasses;
        if (value == AllPackagesLabel)
            packageClasses = Workspace.Classes.ToList();
        else if (BuiltInClassCatalog.IsBuiltInPackage(value))
            packageClasses = new List<ClassNode>();
        else
            packageClasses = Workspace.Classes.Where(c => c.PackageName == value).ToList();

        foreach (var cls in packageClasses)
            Classes.Add(cls);

        foreach (var item in BuildClassHierarchy(packageClasses, Workspace.Classes, value, ShowBuiltInClasses))
            ClassHierarchy.Add(item);

        if (!string.IsNullOrEmpty(preferredClassName))
        {
            var matched = ClassHierarchy.FirstOrDefault(i => i.Name == preferredClassName);
            if (matched is not null)
            {
                SelectedClassItem = matched;
                return;
            }
        }

        var firstInPackage = ClassHierarchy.FirstOrDefault(i => i.IsInCurrentPackage);
        SelectedClassItem = firstInPackage ?? ClassHierarchy.FirstOrDefault();
    }

    partial void OnSelectedClassItemChanged(ClassHierarchyItem? value)
    {
        ExitCreationMode();
        IsAddingProtocol = false;
        SelectedClass = value?.ClassNode;
        if (value?.ClassNode is null)
            RefreshProtocols();
    }

    partial void OnSelectedClassChanged(ClassNode? value)
    {
        RefreshProtocols();
        Designer.OnBrowserClassSelected(value);
    }
    partial void OnIsClassSideChanged(bool value) => RefreshProtocols();

    private void RefreshProtocols(string? selectProtocol = null)
    {
        Protocols.Clear();
        Methods.Clear();

        var activeBuiltIn = SelectedClass is null ? SelectedClassItem?.BuiltInSpec : null;
        if (SelectedClass is null && activeBuiltIn is null)
        {
            SelectedProtocol = null;
            SelectedMethod = null;
            LoadClassDefinitionIntoEditor();
            return;
        }

        Protocols.Add(AllProtocolsLabel);
        var protoSet = new SortedSet<string>(StringComparer.Ordinal);
        if (SelectedClass is not null)
        {
            foreach (var m in Workspace.AllMethods.Where(m => m.ClassName == SelectedClass.Name && m.IsClassSide == IsClassSide))
                protoSet.Add(m.Protocol);

            if (_customProtocols.TryGetValue((SelectedClass.Name, IsClassSide), out var custom))
            {
                foreach (var p in custom)
                    protoSet.Add(p);
            }
        }
        else if (activeBuiltIn is not null)
        {
            foreach (var m in activeBuiltIn.Methods.Where(m => m.IsClassSide == IsClassSide))
                protoSet.Add(m.Protocol);
        }

        foreach (var p in protoSet)
            Protocols.Add(p);

        var targetProtocol = !string.IsNullOrEmpty(selectProtocol) && Protocols.Contains(selectProtocol)
            ? selectProtocol
            : AllProtocolsLabel;

        SelectedProtocol = null;
        SelectedProtocol = targetProtocol;
    }

    partial void OnSelectedProtocolChanged(string? value)
    {
        ExitCreationMode();
        Methods.Clear();

        var activeBuiltIn = SelectedClass is null ? SelectedClassItem?.BuiltInSpec : null;
        if (SelectedClass is null && activeBuiltIn is null)
        {
            SelectedMethod = null;
            LoadClassDefinitionIntoEditor();
            return;
        }

        IEnumerable<MethodNode> sourceMethods = SelectedClass is not null
            ? Workspace.AllMethods.Where(m => m.ClassName == SelectedClass.Name)
            : activeBuiltIn!.Methods;

        var list = sourceMethods
            .Where(m => m.IsClassSide == IsClassSide &&
                        (string.IsNullOrEmpty(value) || value == AllProtocolsLabel || m.Protocol == value));

        foreach (var m in list)
            Methods.Add(m);

        SelectedMethod = null;
        LoadClassDefinitionIntoEditor();
    }

    public void ShowHaltedMethod(string className, string selector)
    {
        var method = Workspace.AllMethods.FirstOrDefault(m =>
            m.ClassName == className && m.Selector == selector);
        if (method is null)
        {
            StatusMessage = $"Device halt at {className}>>{selector}";
            return;
        }

        NavigateToMethod(method);
        StatusMessage = $"Device halt at {className}>>{selector}";
    }

    /// <summary>
    /// Select <paramref name="method"/> in the System Browser (package / class / protocol / method).
    /// </summary>
    public void NavigateToMethod(MethodNode method)
    {
        SelectedTabIndex = 0;

        if (method.FilePath == "<built-in>")
        {
            if (BuiltInClassCatalog.TryGet(method.ClassName, out var spec) &&
                Packages.Contains(spec.PackageName))
            {
                ShowBuiltInClasses = true;
                SelectedPackage = spec.PackageName;
            }
            else if (Packages.Contains(AllPackagesLabel))
            {
                ShowBuiltInClasses = true;
                SelectedPackage = AllPackagesLabel;
            }
        }
        else if (!string.IsNullOrEmpty(method.PackageName) && Packages.Contains(method.PackageName))
        {
            SelectedPackage = method.PackageName;
        }
        else if (Packages.Contains(AllPackagesLabel))
        {
            SelectedPackage = AllPackagesLabel;
        }

        IsClassSide = method.IsClassSide;

        var item = ClassHierarchy.FirstOrDefault(c => c.Name == method.ClassName);
        if (item is not null)
            SelectedClassItem = item;

        var protocol = string.IsNullOrEmpty(method.Protocol) ? AllProtocolsLabel : method.Protocol;
        if (!Protocols.Contains(protocol))
            protocol = AllProtocolsLabel;
        SelectedProtocol = protocol;

        SelectedMethod = Methods.FirstOrDefault(m =>
            m.Selector == method.Selector && m.IsClassSide == method.IsClassSide) ?? method;

        StatusMessage = $"Browsing {method.ClassName}{(method.IsClassSide ? " class" : "")}>>{method.Selector}";
    }

    /// <summary>
    /// Select a workspace or built-in class in the browser and show its class definition.
    /// </summary>
    public bool NavigateToClass(string className)
    {
        var workspaceClass = Workspace.Classes.FirstOrDefault(c => c.Name == className);
        string? package;
        if (workspaceClass is not null)
        {
            package = workspaceClass.PackageName;
        }
        else if (BuiltInClassCatalog.TryGet(className, out var spec))
        {
            ShowBuiltInClasses = true;
            package = spec.PackageName;
        }
        else
        {
            return false;
        }

        SelectedTabIndex = 0;
        if (!string.IsNullOrEmpty(package) && Packages.Contains(package))
            SelectedPackage = package;
        else if (Packages.Contains(AllPackagesLabel))
            SelectedPackage = AllPackagesLabel;

        var item = ClassHierarchy.FirstOrDefault(c => c.Name == className);
        if (item is null)
            return false;

        IsClassSide = false;
        SelectedClassItem = item;
        ShowClassDefinition();
        StatusMessage = workspaceClass is not null
            ? $"{className} is declared in {Path.GetFileName(workspaceClass.FilePath)}:{workspaceClass.StartLine}"
            : $"{className} is a built-in class (package {package}), declared in BuiltInClassCatalog.cs";
        return true;
    }

    partial void OnSelectedMethodChanged(MethodNode? value)
    {
        if (_suppressEditorRefresh) return;

        ExitCreationMode();
        if (value is not null)
        {
            EditorText = value.RawSource;
            var side = value.IsClassSide ? " class" : string.Empty;
            if (value.FilePath == "<built-in>")
            {
                EditorContextLabel = $"Built-in Method — {value.ClassName}{side}>>{value.Selector} [{value.Protocol}] (read-only)";
            }
            else
            {
                var fileName = string.IsNullOrEmpty(value.FilePath) ? "<memory>" : Path.GetFileName(value.FilePath);
                EditorContextLabel = $"Method — {value.ClassName}{side}>>{value.Selector} [{value.Protocol}] ({fileName}:{value.StartLine}) — Ctrl+S / Cmd+S to save";
            }
            RememberSyncedEditor();
        }
        else
        {
            LoadClassDefinitionIntoEditor();
        }
        UpdateBreakpointButtonLabel();
    }

    /// <summary>
    /// An assistant or another editor wrote <c>.st</c> files. The interpreter is already reloaded.
    /// Refresh the browser when the editor still matches the last loaded text. Leave unsaved
    /// keystrokes in place so a later Cmd+S does not need to guess which buffer wins.
    /// </summary>
    public void ApplyExternalSourceReload()
    {
        if (EditorHasUnsavedEdits || Designer.IsDirty)
        {
            StatusMessage = EditorHasUnsavedEdits
                ? "Live app reloaded from disk. The browser editor has unsaved edits and was left unchanged."
                : "Live app reloaded from disk. The visual designer has unsaved edits and was left unchanged.";
            return;
        }

        RefreshProjectsAndPackages(
            preferredClassName: SelectedClass?.Name ?? SelectedClassItem?.Name,
            preferredProtocol: SelectedProtocol,
            preferredSelector: SelectedMethod?.Selector);
        RefreshPreviews();
        Designer.SyncFromWorkspace(SelectedClass?.Name);
        StatusMessage = "Reloaded .st sources from disk. Live app is using the new methods.";
    }

    private bool EditorHasUnsavedEdits =>
        _editorMode != SourceEditorMode.ViewOrEdit || EditorText != _syncedEditorText;

    private void RememberSyncedEditor() => _syncedEditorText = EditorText;

    private void ExitCreationMode()
    {
        _editorMode = SourceEditorMode.ViewOrEdit;
        _newClassTargetPackage = null;
        IsCreatingNewItem = false;
    }

    private void LoadClassDefinitionIntoEditor()
    {
        if (SelectedClass is not null)
        {
            EditorText = SelectedClass.GetDefinitionSource();
            var fileName = string.IsNullOrEmpty(SelectedClass.FilePath) ? "<memory>" : Path.GetFileName(SelectedClass.FilePath);
            EditorContextLabel = $"Class Definition — {SelectedClass.Name} ({fileName}:{SelectedClass.StartLine}) — Ctrl+S / Cmd+S to save";
            RememberSyncedEditor();
            return;
        }

        if (SelectedClassItem is not null)
        {
            if (SelectedClassItem.BuiltInSpec is { } builtIn)
            {
                EditorText = builtIn.GetDefinitionSource();
                EditorContextLabel = $"Built-in Class Definition — {builtIn.Name} [{builtIn.PackageName}] (read-only — click '+ Class' to subclass)";
                RememberSyncedEditor();
                return;
            }

            EditorText = FormatBuiltInClassInfo(SelectedClassItem.Name);
            EditorContextLabel = $"Built-in / External Base Class — {SelectedClassItem.Name} (read-only)";
            RememberSyncedEditor();
            return;
        }

        EditorText = string.Empty;
        EditorContextLabel = string.Empty;
        RememberSyncedEditor();
    }

    public static List<ClassHierarchyItem> BuildClassHierarchy(
        IReadOnlyList<ClassNode> packageClasses,
        IReadOnlyList<ClassNode> allWorkspaceClasses,
        string? selectedPackage = null,
        bool includeBuiltIns = true)
    {
        var packageByName = packageClasses
            .GroupBy(c => c.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var workspaceByName = allWorkspaceClasses
            .GroupBy(c => c.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var parentOf = new Dictionary<string, string?>(StringComparer.Ordinal);
        var includedNames = new HashSet<string>(StringComparer.Ordinal);
        var highlightedBuiltIns = new HashSet<string>(StringComparer.Ordinal);

        string? ResolveSuperclass(string name)
        {
            if (workspaceByName.TryGetValue(name, out var cls))
                return string.IsNullOrWhiteSpace(cls.SuperclassName) ? null : cls.SuperclassName;
            return BuiltInClassCatalog.GetSuperclassName(name);
        }

        void AddWithAncestors(string startName)
        {
            var chainVisited = new HashSet<string>(StringComparer.Ordinal);
            string? curr = startName;
            while (!string.IsNullOrWhiteSpace(curr) && chainVisited.Add(curr))
            {
                includedNames.Add(curr);
                var sup = ResolveSuperclass(curr);
                if (!string.IsNullOrWhiteSpace(sup) && !chainVisited.Contains(sup))
                    parentOf[curr] = sup;
                else
                    parentOf.TryAdd(curr, null);
                curr = sup;
            }
        }

        foreach (var cls in packageClasses)
            AddWithAncestors(cls.Name);

        if (BuiltInClassCatalog.IsBuiltInPackage(selectedPackage))
        {
            foreach (var builtIn in BuiltInClassCatalog.GetPackageClasses(selectedPackage!))
            {
                highlightedBuiltIns.Add(builtIn.Name);
                AddWithAncestors(builtIn.Name);
            }
        }
        else if (selectedPackage == AllPackagesLabel)
        {
            foreach (var builtIn in BuiltInClassCatalog.All)
            {
                highlightedBuiltIns.Add(builtIn.Name);
                AddWithAncestors(builtIn.Name);
            }
        }
        else if (includeBuiltIns)
        {
            foreach (var builtIn in BuiltInClassCatalog.All)
                AddWithAncestors(builtIn.Name);
        }

        var childrenOf = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var roots = new List<string>();
        foreach (var name in includedNames)
        {
            parentOf.TryGetValue(name, out var parent);
            if (string.IsNullOrWhiteSpace(parent) || !includedNames.Contains(parent))
            {
                roots.Add(name);
            }
            else
            {
                if (!childrenOf.TryGetValue(parent, out var list))
                {
                    list = new List<string>();
                    childrenOf[parent] = list;
                }
                list.Add(name);
            }
        }

        roots.Sort(StringComparer.Ordinal);
        foreach (var list in childrenOf.Values)
            list.Sort(StringComparer.Ordinal);

        var result = new List<ClassHierarchyItem>();
        var emitted = new HashSet<string>(StringComparer.Ordinal);

        void EmitSubtree(string name, int depth)
        {
            if (!emitted.Add(name)) return;

            bool inPackage = packageByName.TryGetValue(name, out var pkgNode) || highlightedBuiltIns.Contains(name);
            ClassNode? resolvedNode = pkgNode ?? (workspaceByName.TryGetValue(name, out var extNode) ? extNode : null);
            BuiltInClassCatalog.TryGet(name, out var builtInSpec);

            var displayName = resolvedNode is not null && !packageByName.ContainsKey(name) && selectedPackage != AllPackagesLabel
                ? $"{name} ({resolvedNode.PackageName})"
                : name;

            var fg = inPackage
                ? (builtInSpec is not null && builtInSpec.PackageName == BuiltInClassCatalog.UiPackage ? BuiltInUiClassFg : NormalLineFg)
                : (builtInSpec is not null && builtInSpec.PackageName == BuiltInClassCatalog.UiPackage ? BuiltInUiClassFg : ExternalClassFg);

            var style = inPackage ? FontStyle.Normal : FontStyle.Italic;

            result.Add(new ClassHierarchyItem(
                Name: name,
                DisplayName: displayName,
                Depth: depth,
                IndentMargin: new Thickness(Math.Max(0, depth - 1) * 14, 0, 0, 0),
                TreePrefix: depth == 0 ? string.Empty : "└ ",
                IsInCurrentPackage: inPackage,
                LabelFontStyle: style,
                LabelForeground: fg,
                ClassNode: resolvedNode,
                BuiltInSpec: resolvedNode is null ? builtInSpec : null));

            if (childrenOf.TryGetValue(name, out var kids))
            {
                foreach (var kid in kids)
                    EmitSubtree(kid, depth + 1);
            }
        }

        foreach (var root in roots)
            EmitSubtree(root, 0);

        foreach (var cls in packageClasses)
            EmitSubtree(cls.Name, 0);

        return result;
    }

    private static string FormatBuiltInClassInfo(string className)
        => BuiltInClassCatalog.TryGet(className, out var spec)
            ? spec.GetDefinitionSource()
            : $"\"External base class: {className} (not defined in this workspace)\"";

    [RelayCommand]
    public void ShowClassDefinition()
    {
        if (SelectedClassItem is null && SelectedClass is null) return;
        ExitCreationMode();
        SelectedMethod = null;
        LoadClassDefinitionIntoEditor();
        SelectedTabIndex = 0;
        var name = SelectedClass?.Name ?? SelectedClassItem?.Name ?? "";
        StatusMessage = $"Viewing class definition for {name}.";
    }

    [RelayCommand]
    public void BeginNewClass()
    {
        var pkg = SelectedPackage;
        if (string.IsNullOrWhiteSpace(pkg) || pkg == AllPackagesLabel || BuiltInClassCatalog.IsBuiltInPackage(pkg))
        {
            pkg = Workspace.Classes
                .Select(c => c.PackageName)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(p => p, StringComparer.Ordinal)
                .FirstOrDefault() ?? "App";
        }
        var superclass = SelectedClassItem?.Name ?? SelectedClass?.Name ?? "SmalltalkObject";

        _suppressEditorRefresh = true;
        SelectedMethod = null;
        _suppressEditorRefresh = false;

        _editorMode = SourceEditorMode.NewClass;
        _newClassTargetPackage = pkg;
        IsCreatingNewItem = true;
        SelectedTabIndex = 0;

        EditorText =
            $"{superclass} subclass: #NewClass\n" +
            "    instanceVariableNames: ''\n" +
            "    classVariableNames: ''.";
        EditorContextLabel = $"New Class in package '{pkg}' — edit name/ivars and press Save (Ctrl+S / Cmd+S)";
        StatusMessage = $"Editing new subclass of {superclass} in package '{pkg}'. Press Save (Ctrl+S / Cmd+S) to create.";
    }

    [RelayCommand]
    public void BeginNewProtocol()
    {
        if (SelectedClass is null)
        {
            StatusMessage = SelectedClassItem?.BuiltInSpec is not null
                ? $"Built-in class '{SelectedClassItem.Name}' is read-only. Click '+ Class' to subclass it."
                : "Select a concrete class first to create a protocol.";
            return;
        }

        NewProtocolName = string.Empty;
        IsAddingProtocol = true;
    }

    [RelayCommand]
    public void ConfirmNewProtocol()
    {
        if (SelectedClass is null)
        {
            IsAddingProtocol = false;
            return;
        }

        var name = NewProtocolName.Trim().Trim('\'');
        if (string.IsNullOrWhiteSpace(name) || name == AllProtocolsLabel)
        {
            StatusMessage = "Enter a valid protocol name (e.g. 'actions' or 'ui-views').";
            return;
        }

        var key = (SelectedClass.Name, IsClassSide);
        if (!_customProtocols.TryGetValue(key, out var set))
        {
            set = new HashSet<string>(StringComparer.Ordinal);
            _customProtocols[key] = set;
        }
        set.Add(name);

        IsAddingProtocol = false;
        NewProtocolName = string.Empty;
        RefreshProtocols(selectProtocol: name);
        StatusMessage = $"Created protocol '{name}' on {SelectedClass.Name}. Click '+ Method' to add a method to it.";
    }

    [RelayCommand]
    public void CancelNewProtocol()
    {
        IsAddingProtocol = false;
        NewProtocolName = string.Empty;
    }

    [RelayCommand]
    public void BeginNewMethod()
    {
        if (SelectedClass is null)
        {
            StatusMessage = SelectedClassItem?.BuiltInSpec is not null
                ? $"Built-in class '{SelectedClassItem.Name}' is read-only. Click '+ Class' to subclass it."
                : "Select a concrete class first to create a method.";
            return;
        }

        var protocol = !string.IsNullOrWhiteSpace(SelectedProtocol) && SelectedProtocol != AllProtocolsLabel
            ? SelectedProtocol
            : "as yet unclassified";
        var side = IsClassSide ? " class" : string.Empty;

        _suppressEditorRefresh = true;
        SelectedMethod = null;
        _suppressEditorRefresh = false;

        _editorMode = SourceEditorMode.NewMethod;
        IsCreatingNewItem = true;
        SelectedTabIndex = 0;

        EditorText =
            $"{SelectedClass.Name}{side} >> newMethod [\n" +
            $"    <protocol: '{protocol}'>\n" +
            "    ^ self\n" +
            "]";
        EditorContextLabel = $"New Method on {SelectedClass.Name}{side} [{protocol}] — edit selector/body and press Save (Ctrl+S / Cmd+S)";
        StatusMessage = $"Editing new method on {SelectedClass.Name}{side} in protocol '{protocol}'. Press Save (Ctrl+S / Cmd+S) to create.";
    }

    [RelayCommand]
    public void CancelNewItem()
    {
        ExitCreationMode();
        if (SelectedMethod is not null)
            OnSelectedMethodChanged(SelectedMethod);
        else
            LoadClassDefinitionIntoEditor();
        StatusMessage = "Cancelled creation.";
    }

    /// <summary>
    /// Set by the window: shows the "define property" dialog and returns the choices,
    /// or null when the user cancels the save.
    /// </summary>
    public Func<IReadOnlyList<MissingWidgetProperty>, Task<IReadOnlyList<(MissingWidgetProperty Missing, string? DefineOnClass)>?>>? AskToDefineProperties { get; set; }

    /// <summary>
    /// Before saving, find <c>name:</c> messages the receiving widget class does not understand and
    /// let the user define them as properties. Returns false when the save should stop.
    /// </summary>
    private async Task<bool> ResolveMissingPropertiesAsync()
    {
        if (AskToDefineProperties is null)
            return true;
        if (_editorMode != SourceEditorMode.NewMethod && SelectedMethod is null)
            return true;

        var repo = PrimitiveImplementationBrowser.TryFindRepoRoot(
            AppContext.BaseDirectory, Workspace.ProjectRoot, Environment.CurrentDirectory);
        var missing = MissingWidgetProperties.Find(EditorText, Workspace.Classes, Workspace.AllMethods, repo);
        if (missing.Count == 0)
            return true;

        var choices = await AskToDefineProperties(missing);
        if (choices is null)
        {
            StatusMessage = "Save cancelled.";
            return false;
        }

        var fallbackFile = SelectedMethod?.FilePath is { } path && path != "<built-in>"
            ? path
            : SelectedClass?.FilePath ?? string.Empty;
        var pending = EditorText;
        foreach (var (item, className) in choices)
        {
            if (className is null)
                continue;
            var (ok, error) = Workspace.DefineWidgetProperty(className, item.Selector, fallbackFile);
            if (!ok)
            {
                StatusMessage = error ?? $"Could not define {className}>>{item.Selector}.";
                return false;
            }
        }
        if (EditorText != pending)
            EditorText = pending;
        return true;
    }

    [RelayCommand]
    public async Task SaveMethod()
    {
        if (!await ResolveMissingPropertiesAsync())
            return;

        if (SelectedTabIndex == VisualDesignerTabIndex && Designer.CanEditTree && Designer.IsDirty)
        {
            Designer.ApplyToSource();
            return;
        }

        if (_editorMode == SourceEditorMode.NewClass)
        {
            var pkg = _newClassTargetPackage ?? SelectedPackage ?? "App";
            var (ok, createdClassName, error) = Workspace.CreateClass(pkg, EditorText);
            if (!ok)
            {
                StatusMessage = error ?? "Failed to create class.";
                return;
            }

            ExitCreationMode();
            RefreshProjectsAndPackages(preferredClassName: createdClassName, keepClassDefinitionMode: true);
            RefreshPreviews();
            Designer.SyncFromWorkspace(createdClassName);
            StatusMessage = $"Created class #{createdClassName} in package '{pkg}' & extracted native targets.";
            return;
        }

        if (_editorMode == SourceEditorMode.NewMethod)
        {
            if (SelectedClass is null)
            {
                StatusMessage = "Select a concrete class before saving a new method.";
                return;
            }

            var (ok, created, error) = Workspace.CreateMethod(SelectedClass, EditorText);
            if (!ok || created is null)
            {
                StatusMessage = error ?? "Failed to create method.";
                return;
            }

            ExitCreationMode();
            IsClassSide = created.IsClassSide;
            RefreshProjectsAndPackages(
                preferredClassName: created.ClassName,
                keepClassDefinitionMode: false,
                preferredProtocol: created.Protocol,
                preferredSelector: created.Selector);
            RefreshPreviews();
            Designer.SyncFromWorkspace(created.ClassName);
            var side = created.IsClassSide ? " class" : string.Empty;
            StatusMessage = $"Created {created.ClassName}{side}>>{created.Selector} [{created.Protocol}] & extracted native targets.";
            return;
        }

        if (SelectedMethod is not null)
        {
            if (SelectedMethod.FilePath == "<built-in>")
            {
                StatusMessage = $"Built-in method '{SelectedMethod.ClassName}>>{SelectedMethod.Selector}' is read-only.";
                return;
            }

            var savedClass = SelectedMethod.ClassName;
            var savedSelector = SelectedMethod.Selector;
            try
            {
                Workspace.SaveMethodSource(SelectedMethod, EditorText);
            }
            catch (InvalidOperationException ex)
            {
                StatusMessage = ex.Message;
                return;
            }
            RefreshProjectsAndPackages();
            RefreshPreviews();
            Designer.SyncFromWorkspace(savedClass);
            StatusMessage = $"Saved {savedClass}>>{savedSelector} & extracted native targets.";
            return;
        }

        if (SelectedClass is not null)
        {
            var (ok, savedClassName, error) = Workspace.SaveClassDefinition(SelectedClass, EditorText);
            if (!ok)
            {
                StatusMessage = error ?? "Failed to save class definition.";
                return;
            }

            RefreshProjectsAndPackages(preferredClassName: savedClassName, keepClassDefinitionMode: true);
            RefreshPreviews();
            StatusMessage = $"Saved class definition for {savedClassName} & extracted native targets.";
            return;
        }

        if (SelectedClassItem is not null)
        {
            StatusMessage = $"Built-in/external base class '{SelectedClassItem.Name}' is read-only.";
        }
    }

    [RelayCommand]
    public void ExtractAndBuildProject()
    {
        Workspace.RebuildAllTargets();
        RefreshPreviews();
        var outFolder = Workspace.LastResolvedSpec?.Definition.Name ?? "Default";
        StatusMessage = $"Extracted & emitted native project to Generated/{outFolder}/";
    }

    [RelayCommand]
    public void ToggleBreakpointForSelectedMethod()
    {
        if (SelectedMethod is null)
        {
            StatusMessage = "Select a method first to toggle a breakpoint.";
            return;
        }

        if (SelectedMethod.FilePath == "<built-in>")
        {
            StatusMessage = $"Built-in primitive method '{SelectedMethod.ClassName}>>{SelectedMethod.Selector}' cannot have breakpoints.";
            return;
        }

        var key = SmalltalkDebugger.MakeBreakpointKey(
            SelectedMethod.ClassName,
            SelectedMethod.Selector,
            SelectedMethod.IsClassSide);

        var added = Workspace.Interpreter.Debugger.ToggleBreakpoint(key);
        StatusMessage = added ? $"Breakpoint set on {key}." : $"Breakpoint removed from {key}.";
    }

    [RelayCommand]
    public void RemoveSelectedBreakpoint()
    {
        if (string.IsNullOrWhiteSpace(SelectedBreakpoint)) return;
        Workspace.Interpreter.Debugger.RemoveBreakpoint(SelectedBreakpoint);
    }

    [RelayCommand]
    public void ClearAllBreakpoints()
    {
        Workspace.Interpreter.Debugger.ClearBreakpoints();
        StatusMessage = "Cleared all breakpoints.";
    }

    [RelayCommand]
    public void ContinueDebug()
    {
        var dbg = Workspace.Interpreter.Debugger;
        if (!dbg.IsPaused) return;
        dbg.Resume(DebugStepAction.Continue);
    }

    [RelayCommand]
    public void StepOverDebug()
    {
        var dbg = Workspace.Interpreter.Debugger;
        if (!dbg.IsPaused) return;
        dbg.Resume(DebugStepAction.StepOver);
    }

    [RelayCommand]
    public void StepIntoDebug()
    {
        var dbg = Workspace.Interpreter.Debugger;
        if (!dbg.IsPaused) return;
        dbg.Resume(DebugStepAction.StepInto);
    }

    [RelayCommand]
    public void StepOutDebug()
    {
        var dbg = Workspace.Interpreter.Debugger;
        if (!dbg.IsPaused) return;
        dbg.Resume(DebugStepAction.StepOut);
    }

    [RelayCommand]
    public void AbortDebug()
    {
        var dbg = Workspace.Interpreter.Debugger;
        if (dbg.IsPaused)
            dbg.Resume(DebugStepAction.Abort);
        else
            dbg.ResetStepState(force: true);

        // Clear UI pause chrome immediately — Resumed may be a no-op if nothing was paused.
        IsDebuggerPaused = false;
        CurrentDebugStatement = string.Empty;
        CallStack.Clear();
        FrameVariables.Clear();
        FrameSourceLines.Clear();
        SelectedFrameSource = string.Empty;
        DebuggerStatusText = "Aborted — idle.";
        StatusMessage = "Debug session aborted.";
    }

    [RelayCommand]
    public void EvaluateInPausedFrame()
    {
        if (!IsDebuggerPaused || string.IsNullOrWhiteSpace(DebugEvalInput)) return;
        var frame = SelectedCallFrame ?? CallStack.FirstOrDefault();
        if (frame is null) return;

        try
        {
            var result = Workspace.Interpreter.Debugger.EvaluateInFrame(
                Workspace.Interpreter,
                frame,
                DebugEvalInput);
            DebugEvalResult = $"=> {SmalltalkInterpreter.FormatValue(result)}";
        }
        catch (Exception ex)
        {
            DebugEvalResult = $"Error: {ex.Message}";
        }
    }

    [RelayCommand]
    public void ClearTranscriptAndTrace()
    {
        Workspace.Interpreter.Debugger.ClearTranscript();
        TraceEntries.Clear();
    }

    public void RefreshPreviews()
    {
        SwiftPreview = Workspace.EmitSwift();
        KotlinPreview = Workspace.EmitKotlin();
        CsharpPreview = Workspace.EmitCSharp();
        CsharpDesktopPreview = Workspace.EmitCSharpDesktop();

        ExtractionDiagnostics.Clear();
        if (Workspace.LastResolvedSpec is { } spec)
        {
            ExtractionSummary = spec.BuildSummaryReport();
            foreach (var d in spec.Diagnostics)
                ExtractionDiagnostics.Add(d);
        }
        else
        {
            ExtractionSummary = $"Unfiltered Workspace Mode: Emitting all {Workspace.Classes.Count} classes and {Workspace.AllMethods.Count} methods.";
        }
    }
}
