using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using St2Native.Core.Ast;
using St2Native.Core.Interpreter;
using St2Native.Core.Project;
using St2Native.Core.Workspace;

namespace SmalltalkBrowser.ViewModels;

public sealed record DebugSourceLine(
    int LineNumber,
    string Marker,
    string Text,
    bool IsCurrentLine,
    IBrush RowBackground,
    IBrush TextForeground);

public partial class SystemBrowserViewModel : ObservableObject
{
    public const int DebuggerTabIndex = 7;
    public const int TranscriptTabIndex = 8;
    public const string AllProtocolsLabel = "-- all --";
    private const int MaxTraceEntries = 500;

    private static readonly IBrush NormalLineBg = Brushes.Transparent;
    private static readonly IBrush ActiveLineBg = new SolidColorBrush(Color.Parse("#313244"));
    private static readonly IBrush NormalLineFg = new SolidColorBrush(Color.Parse("#CDD6F4"));
    private static readonly IBrush ActiveLineFg = new SolidColorBrush(Color.Parse("#F9E2AF"));

    public SmalltalkWorkspace Workspace { get; }

    public ObservableCollection<string> ProjectOptions { get; } = new();
    public ObservableCollection<string> Packages { get; } = new();
    public ObservableCollection<ClassNode> Classes { get; } = new();
    public ObservableCollection<string> Protocols { get; } = new();
    public ObservableCollection<MethodNode> Methods { get; } = new();
    public ObservableCollection<ExtractionDiagnostic> ExtractionDiagnostics { get; } = new();

    public ObservableCollection<DebugFrameSnapshot> CallStack { get; } = new();
    public ObservableCollection<DebugVariableItem> FrameVariables { get; } = new();
    public ObservableCollection<DebugSourceLine> FrameSourceLines { get; } = new();
    public ObservableCollection<string> ActiveBreakpoints { get; } = new();
    public ObservableCollection<string> TraceEntries { get; } = new();

    [ObservableProperty] private string? selectedProjectOption;
    [ObservableProperty] private string? selectedPackage;
    [ObservableProperty] private ClassNode? selectedClass;
    [ObservableProperty] private bool isClassSide;
    [ObservableProperty] private string? selectedProtocol;
    [ObservableProperty] private MethodNode? selectedMethod;

    [ObservableProperty] private string editorText = string.Empty;
    [ObservableProperty] private string editorContextLabel = string.Empty;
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

    public event Action? DebuggerActivated;

    public SystemBrowserViewModel(SmalltalkWorkspace workspace)
    {
        Workspace = workspace;
        AttachDebugger();
        RefreshProjectsAndPackages();
        RefreshPreviews();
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

        foreach (var line in BuildSourceLines(source, value.CurrentStatement, value.StartLine))
            FrameSourceLines.Add(line);
    }

    private static List<DebugSourceLine> BuildSourceLines(string source, string currentStatement, int startLine)
    {
        var rawLines = source.Replace("\r\n", "\n").Split('\n');
        var firstStmtLine = currentStatement
            .Replace("\r\n", "\n")
            .Split('\n')
            .Select(l => l.Trim().TrimEnd('.'))
            .FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)) ?? string.Empty;

        int matchedIndex = -1;
        if (!string.IsNullOrEmpty(firstStmtLine))
        {
            for (int i = 0; i < rawLines.Length; i++)
            {
                var trimmed = rawLines[i].Trim();
                if (trimmed.StartsWith('"') && trimmed.EndsWith('"')) continue;
                if (trimmed.StartsWith("<protocol:", StringComparison.Ordinal)) continue;
                if (trimmed.TrimEnd('.').Equals(firstStmtLine, StringComparison.Ordinal) ||
                    trimmed.Contains(firstStmtLine, StringComparison.Ordinal))
                {
                    matchedIndex = i;
                    break;
                }
            }
        }

        int lineOffset = startLine > 0 ? startLine : 1;
        var result = new List<DebugSourceLine>(rawLines.Length);
        for (int i = 0; i < rawLines.Length; i++)
        {
            bool isActive = i == matchedIndex;
            result.Add(new DebugSourceLine(
                LineNumber: lineOffset + i,
                Marker: isActive ? "▶" : " ",
                Text: rawLines[i],
                IsCurrentLine: isActive,
                RowBackground: isActive ? ActiveLineBg : NormalLineBg,
                TextForeground: isActive ? ActiveLineFg : NormalLineFg));
        }
        return result;
    }

    public void RefreshBreakpoints()
    {
        ActiveBreakpoints.Clear();
        foreach (var bp in Workspace.Interpreter.Debugger.GetBreakpoints())
            ActiveBreakpoints.Add(bp);
        UpdateBreakpointButtonLabel();
    }

    private void UpdateBreakpointButtonLabel()
    {
        if (SelectedMethod is null)
        {
            BreakpointButtonLabel = "○ Breakpoint";
            return;
        }

        var key = SmalltalkDebugger.MakeBreakpointKey(
            SelectedMethod.ClassName,
            SelectedMethod.Selector,
            SelectedMethod.IsClassSide);

        BreakpointButtonLabel = Workspace.Interpreter.Debugger.HasBreakpoint(key)
            ? "● Breakpoint"
            : "○ Breakpoint";
    }

    public void RefreshProjectsAndPackages(string? preferredClassName = null, bool keepClassDefinitionMode = false)
    {
        var prevProject = SelectedProjectOption;
        var prevPkg = SelectedPackage;
        var prevClassName = preferredClassName ?? SelectedClass?.Name;
        var prevProtocol = SelectedProtocol;
        var prevSelector = keepClassDefinitionMode ? null : SelectedMethod?.Selector;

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
        foreach (var pkg in Workspace.Classes.Select(c => c.PackageName).Distinct().OrderBy(p => p))
            Packages.Add(pkg);

        var targetPkg = Packages.Contains(prevPkg ?? "") ? prevPkg : Packages.FirstOrDefault();
        SelectedPackage = null;
        SelectedPackage = targetPkg;

        if (!string.IsNullOrEmpty(prevClassName))
        {
            var matchedClass = Classes.FirstOrDefault(c => c.Name == prevClassName);
            if (matchedClass is not null)
                SelectedClass = matchedClass;
        }

        if (!string.IsNullOrEmpty(prevProtocol) && Protocols.Contains(prevProtocol))
            SelectedProtocol = prevProtocol;

        if (!string.IsNullOrEmpty(prevSelector))
        {
            var matchedMethod = Methods.FirstOrDefault(m => m.Selector == prevSelector);
            if (matchedMethod is not null)
                SelectedMethod = matchedMethod;
        }
        else if (SelectedClass is not null)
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
    {
        Classes.Clear();
        if (string.IsNullOrEmpty(value))
        {
            SelectedClass = null;
            return;
        }
        foreach (var cls in Workspace.Classes.Where(c => c.PackageName == value))
            Classes.Add(cls);
        SelectedClass = Classes.FirstOrDefault();
    }

    partial void OnSelectedClassChanged(ClassNode? value) => RefreshProtocols();
    partial void OnIsClassSideChanged(bool value) => RefreshProtocols();

    private void RefreshProtocols()
    {
        Protocols.Clear();
        Methods.Clear();
        if (SelectedClass is null)
        {
            SelectedProtocol = null;
            SelectedMethod = null;
            EditorText = string.Empty;
            EditorContextLabel = string.Empty;
            return;
        }

        Protocols.Add(AllProtocolsLabel);
        var protos = Workspace.AllMethods
            .Where(m => m.ClassName == SelectedClass.Name && m.IsClassSide == IsClassSide)
            .Select(m => m.Protocol)
            .Distinct()
            .OrderBy(p => p);

        foreach (var p in protos)
            Protocols.Add(p);

        SelectedProtocol = null;
        SelectedProtocol = AllProtocolsLabel;
    }

    partial void OnSelectedProtocolChanged(string? value)
    {
        Methods.Clear();
        if (SelectedClass is null)
        {
            SelectedMethod = null;
            EditorText = string.Empty;
            EditorContextLabel = string.Empty;
            return;
        }

        var list = Workspace.AllMethods
            .Where(m => m.ClassName == SelectedClass.Name &&
                        m.IsClassSide == IsClassSide &&
                        (string.IsNullOrEmpty(value) || value == AllProtocolsLabel || m.Protocol == value));

        foreach (var m in list)
            Methods.Add(m);

        SelectedMethod = null;
        LoadClassDefinitionIntoEditor();
    }

    partial void OnSelectedMethodChanged(MethodNode? value)
    {
        if (value is not null)
        {
            EditorText = value.RawSource;
            var side = value.IsClassSide ? " class" : string.Empty;
            var fileName = string.IsNullOrEmpty(value.FilePath) ? "<memory>" : Path.GetFileName(value.FilePath);
            EditorContextLabel = $"Method — {value.ClassName}{side}>>{value.Selector} [{value.Protocol}] ({fileName}:{value.StartLine}) — Ctrl+S / Cmd+S to save";
        }
        else
        {
            LoadClassDefinitionIntoEditor();
        }
        UpdateBreakpointButtonLabel();
    }

    private void LoadClassDefinitionIntoEditor()
    {
        if (SelectedClass is null)
        {
            EditorText = string.Empty;
            EditorContextLabel = string.Empty;
            return;
        }

        EditorText = SelectedClass.GetDefinitionSource();
        var fileName = string.IsNullOrEmpty(SelectedClass.FilePath) ? "<memory>" : Path.GetFileName(SelectedClass.FilePath);
        EditorContextLabel = $"Class Definition — {SelectedClass.Name} ({fileName}:{SelectedClass.StartLine}) — Ctrl+S / Cmd+S to save";
    }

    [RelayCommand]
    public void ShowClassDefinition()
    {
        if (SelectedClass is null) return;
        SelectedMethod = null;
        LoadClassDefinitionIntoEditor();
        SelectedTabIndex = 0;
        StatusMessage = $"Viewing class definition for {SelectedClass.Name}.";
    }

    [RelayCommand]
    public void SaveMethod()
    {
        if (SelectedMethod is not null)
        {
            var savedClass = SelectedMethod.ClassName;
            var savedSelector = SelectedMethod.Selector;
            Workspace.SaveMethodSource(SelectedMethod, EditorText);
            RefreshProjectsAndPackages();
            RefreshPreviews();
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
    public void ContinueDebug() => Workspace.Interpreter.Debugger.Resume(DebugStepAction.Continue);

    [RelayCommand]
    public void StepOverDebug() => Workspace.Interpreter.Debugger.Resume(DebugStepAction.StepOver);

    [RelayCommand]
    public void StepIntoDebug() => Workspace.Interpreter.Debugger.Resume(DebugStepAction.StepInto);

    [RelayCommand]
    public void StepOutDebug() => Workspace.Interpreter.Debugger.Resume(DebugStepAction.StepOut);

    [RelayCommand]
    public void AbortDebug()
    {
        Workspace.Interpreter.Debugger.Resume(DebugStepAction.Abort);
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
