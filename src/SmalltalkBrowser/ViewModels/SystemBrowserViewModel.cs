using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using St2Native.Core.Ast;
using St2Native.Core.Project;
using St2Native.Core.Workspace;

namespace SmalltalkBrowser.ViewModels;

public partial class SystemBrowserViewModel : ObservableObject
{
    public SmalltalkWorkspace Workspace { get; }

    public ObservableCollection<string> ProjectOptions { get; } = new();
    public ObservableCollection<string> Packages { get; } = new();
    public ObservableCollection<ClassNode> Classes { get; } = new();
    public ObservableCollection<string> Protocols { get; } = new();
    public ObservableCollection<MethodNode> Methods { get; } = new();
    public ObservableCollection<ExtractionDiagnostic> ExtractionDiagnostics { get; } = new();

    [ObservableProperty] private string? selectedProjectOption;
    [ObservableProperty] private string? selectedPackage;
    [ObservableProperty] private ClassNode? selectedClass;
    [ObservableProperty] private bool isClassSide;
    [ObservableProperty] private string? selectedProtocol;
    [ObservableProperty] private MethodNode? selectedMethod;

    [ObservableProperty] private string editorText = string.Empty;
    [ObservableProperty] private string workspacePlaygroundText = "\"Select an expression and press Print It (Ctrl+P)\"\nPricingEngine calculateTotalFor: 100 taxRate: 0.08";
    [ObservableProperty] private string swiftPreview = string.Empty;
    [ObservableProperty] private string kotlinPreview = string.Empty;
    [ObservableProperty] private string csharpPreview = string.Empty;
    [ObservableProperty] private string csharpDesktopPreview = string.Empty;
    [ObservableProperty] private string extractionSummary = string.Empty;
    [ObservableProperty] private string statusMessage = "Ready";

    public SystemBrowserViewModel(SmalltalkWorkspace workspace)
    {
        Workspace = workspace;
        RefreshProjectsAndPackages();
        RefreshPreviews();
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
