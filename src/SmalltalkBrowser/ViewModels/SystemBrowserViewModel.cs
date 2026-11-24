using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using St2Native.Core.Ast;
using St2Native.Core.Interpreter;
using St2Native.Core.Project;
using St2Native.Core.Workspace;

namespace SmalltalkBrowser.ViewModels;

public partial class SystemBrowserViewModel : ObservableObject
{
    public const int DebuggerTabIndex = 7;
    public const int TranscriptTabIndex = 8;
    private const int MaxTraceEntries = 500;

    public SmalltalkWorkspace Workspace { get; }

    public ObservableCollection<string> ProjectOptions { get; } = new();
    public ObservableCollection<string> Packages { get; } = new();
    public ObservableCollection<ClassNode> Classes { get; } = new();
    public ObservableCollection<string> Protocols { get; } = new();
    public ObservableCollection<MethodNode> Methods { get; } = new();
    public ObservableCollection<ExtractionDiagnostic> ExtractionDiagnostics { get; } = new();

    public ObservableCollection<DebugFrameSnapshot> CallStack { get; } = new();
    public ObservableCollection<DebugVariableItem> FrameVariables { get; } = new();
    public ObservableCollection<string> ActiveBreakpoints { get; } = new();
    public ObservableCollection<string> TraceEntries { get; } = new();

    [ObservableProperty] private string? selectedProjectOption;
    [ObservableProperty] private string? selectedPackage;
    [ObservableProperty] private ClassNode? selectedClass;
    [ObservableProperty] private bool isClassSide;
    [ObservableProperty] private string? selectedProtocol;
    [ObservableProperty] private MethodNode? selectedMethod;

    [ObservableProperty] private string editorText = string.Empty;
    [ObservableProperty] private string workspacePlaygroundText =
        "\"Select an expression and press Print It (Ctrl+P / Cmd+P) or Debug It (Ctrl+D / Cmd+D)\"\n" +
        "PricingEngine calculateTotalFor: 100 taxRate: 0.08\n\n" +
        "\"Step through CounterApp with Transcript output (or add 'self halt.' inside a method):\"\n" +
        "| app model |\n" +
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

    public SystemBrowserViewModel(SmalltalkWorkspace workspace)
    {
        Workspace = workspace;
        AttachDebugger();
        RefreshProjectsAndPackages();
        RefreshPreviews();
    }

    private void AttachDebugger()
    {
        var dbg = Workspace.Interpreter.Debugger;
        dbg.IsInteractiveAttached = true;

        dbg.Paused += snapshot => PostUi(() =>
        {
            IsDebuggerPaused = true;
            DebuggerStatusText = $"PAUSED [{snapshot.Reason}] at {snapshot.LocationDisplay}";
            CurrentDebugStatement = snapshot.CurrentStatement;
            StatusMessage = $"Debugger paused ({snapshot.Reason}) at {snapshot.LocationDisplay}";

            CallStack.Clear();
            foreach (var frame in snapshot.CallStack)
                CallStack.Add(frame);

            SelectedCallFrame = CallStack.FirstOrDefault();
            SelectedTabIndex = DebuggerTabIndex;
        });

        dbg.Resumed += () => PostUi(() =>
        {
            IsDebuggerPaused = false;
            DebuggerStatusText = "Running...";
            CurrentDebugStatement = string.Empty;
            CallStack.Clear();
            FrameVariables.Clear();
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
        if (value is null)
        {
            SelectedFrameSource = string.Empty;
            return;
        }

        foreach (var v in value.Variables)
            FrameVariables.Add(v);

        SelectedFrameSource = string.IsNullOrWhiteSpace(value.MethodSource)
            ? value.CurrentStatement
            : value.MethodSource;
        CurrentDebugStatement = value.CurrentStatement;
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

    public void RefreshProjectsAndPackages()
    {
        var prevProject = SelectedProjectOption;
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

        var prevPkg = SelectedPackage;
        Packages.Clear();
        foreach (var pkg in Workspace.Classes.Select(c => c.PackageName).Distinct().OrderBy(p => p))
            Packages.Add(pkg);

        SelectedPackage = Packages.Contains(prevPkg ?? "") ? prevPkg : Packages.FirstOrDefault();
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
        if (string.IsNullOrEmpty(value)) return;
        foreach (var cls in Workspace.Classes.Where(c => c.PackageName == value))
            Classes.Add(cls);
        SelectedClass = Classes.FirstOrDefault();
    }

    partial void OnSelectedClassChanged(ClassNode? value) => RefreshProtocols();
    partial void OnIsClassSideChanged(bool value) => RefreshProtocols();

    private void RefreshProtocols()
    {
        Protocols.Clear();
        if (SelectedClass is null) return;

        var protos = Workspace.AllMethods
            .Where(m => m.ClassName == SelectedClass.Name && m.IsClassSide == IsClassSide)
            .Select(m => m.Protocol)
            .Distinct()
            .OrderBy(p => p);

        foreach (var p in protos)
            Protocols.Add(p);

        SelectedProtocol = Protocols.FirstOrDefault();
    }

    partial void OnSelectedProtocolChanged(string? value)
    {
        Methods.Clear();
        if (SelectedClass is null || string.IsNullOrEmpty(value)) return;

        var list = Workspace.AllMethods
            .Where(m => m.ClassName == SelectedClass.Name &&
                        m.IsClassSide == IsClassSide &&
                        m.Protocol == value);

        foreach (var m in list)
            Methods.Add(m);

        SelectedMethod = Methods.FirstOrDefault();
    }

    partial void OnSelectedMethodChanged(MethodNode? value)
    {
        EditorText = value?.RawSource ?? string.Empty;
        UpdateBreakpointButtonLabel();
    }

    [RelayCommand]
    public void SaveMethod()
    {
        if (SelectedMethod is null) return;
        Workspace.SaveMethodSource(SelectedMethod, EditorText);
        RefreshProjectsAndPackages();
        RefreshPreviews();
        StatusMessage = $"Saved {SelectedMethod.ClassName}>>{SelectedMethod.Selector} & extracted native targets.";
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
