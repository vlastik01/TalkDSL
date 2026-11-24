using St2Native.Core.Ast;
using St2Native.Core.Emitters;
using St2Native.Core.Interpreter;
using St2Native.Core.Parsing;
using St2Native.Core.Project;

namespace St2Native.Core.Workspace;

public class SmalltalkWorkspace
{
    public string ProjectRoot { get; }
    public List<ClassNode> Classes { get; } = new();
    public List<MethodNode> AllMethods { get; } = new();
    public List<SmallSharpProjectDefinition> DiscoveredProjects { get; } = new();
    public SmallSharpProjectDefinition? ActiveProject { get; set; }
    public ResolvedProjectSpec? LastResolvedSpec { get; private set; }
    public SelectorMapper Mapper { get; }
    public SmalltalkInterpreter Interpreter { get; }

    public SmalltalkWorkspace(string projectRoot)
    {
        ProjectRoot = projectRoot;
        Mapper = SelectorMapper.LoadFromDirectory(projectRoot);
        Interpreter = new SmalltalkInterpreter(projectRoot, Classes, AllMethods);
        Reload();
    }

    public void Reload()
    {
        Classes.Clear();
        AllMethods.Clear();
        var parser = new SmalltalkParser();

        var stFiles = Directory.GetFiles(ProjectRoot, "*.st", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}Generated{Path.DirectorySeparatorChar}"))
            .OrderBy(f => f);

        foreach (var file in stFiles)
        {
            var (cls, methods) = parser.ParseFile(file);
            Classes.AddRange(cls);
            AllMethods.AddRange(methods);
        }

        foreach (var cls in Classes)
        {
            cls.Methods = AllMethods.Where(m => m.ClassName == cls.Name).ToList();
        }

        Interpreter.ReloadDefinitions(Classes, AllMethods);

        var prevActiveName = ActiveProject?.ProjectClassName;
        DiscoveredProjects.Clear();
        using (Interpreter.Debugger.Suspend())
        {
            DiscoveredProjects.AddRange(ProjectExtractor.DiscoverProjects(Classes, AllMethods, Interpreter));
        }

        if (!string.IsNullOrEmpty(prevActiveName))
            ActiveProject = DiscoveredProjects.FirstOrDefault(p => p.ProjectClassName == prevActiveName);
        ActiveProject ??= DiscoveredProjects.FirstOrDefault();

        RefreshResolvedProject();
    }

    public ResolvedProjectSpec? RefreshResolvedProject()
    {
        if (ActiveProject is null)
        {
            LastResolvedSpec = null;
            return null;
        }

        LastResolvedSpec = ProjectExtractor.Extract(
            ActiveProject,
            Classes,
            AllMethods,
            Mapper,
            ProjectRoot);
        return LastResolvedSpec;
    }

    public void SaveMethodSource(MethodNode method, string newMethodSource)
    {
        if (string.IsNullOrEmpty(method.FilePath) || !File.Exists(method.FilePath))
            return;

        var fullFileText = File.ReadAllText(method.FilePath);
        var updatedFileText = fullFileText[..method.StartOffset]
                            + newMethodSource
                            + fullFileText[method.EndOffset..];

        File.WriteAllText(method.FilePath, updatedFileText);
        Reload();
        RebuildAllTargets();
    }

    public (bool Success, string? SavedClassName, string? Error) SaveClassDefinition(ClassNode cls, string newClassSource)
    {
        if (string.IsNullOrEmpty(cls.FilePath) || !File.Exists(cls.FilePath))
            return (false, null, $"Source file not found for class '{cls.Name}'.");

        var trimmed = newClassSource.Trim();
        var parser = new SmalltalkParser();
        var (parsedClasses, _) = parser.ParseSource(trimmed, cls.FilePath, cls.Platform, cls.PackageName);
        if (parsedClasses.Count != 1)
        {
            return (false, null,
                "Invalid class definition. Expected: Superclass subclass: #Name instanceVariableNames: '...' classVariableNames: '...'.");
        }

        var fullFileText = File.ReadAllText(cls.FilePath);
        if (cls.StartOffset < 0 || cls.EndOffset <= cls.StartOffset || cls.EndOffset > fullFileText.Length)
            return (false, null, $"Class definition offset out of range for '{cls.Name}'.");

        var updatedFileText = fullFileText[..cls.StartOffset]
                            + trimmed
                            + fullFileText[cls.EndOffset..];

        File.WriteAllText(cls.FilePath, updatedFileText);
        Reload();
        RebuildAllTargets();
        return (true, parsedClasses[0].Name, null);
    }

    public void RebuildAllTargets()
    {
        var resolved = RefreshResolvedProject();
        var targetClasses = resolved?.Classes ?? Classes.Where(c => c.SuperclassName != "SmallSharpProject").ToList();
        var targetMethods = resolved?.Methods ?? AllMethods;
        var outFolderName = resolved?.Definition.Name ?? "Default";

        var baseOut = Path.Combine(ProjectRoot, "Generated", outFolderName);
        var swiftDir = Path.Combine(baseOut, "Swift");
        var kotlinDir = Path.Combine(baseOut, "Kotlin");
        var csharpDir = Path.Combine(baseOut, "CSharp");
        var desktopDir = Path.Combine(baseOut, "CSharpDesktop");

        Directory.CreateDirectory(swiftDir);
        Directory.CreateDirectory(kotlinDir);
        Directory.CreateDirectory(csharpDir);
        Directory.CreateDirectory(desktopDir);

        var swiftEmitter = new SwiftEmitter(Mapper);
        var kotlinEmitter = new KotlinEmitter(Mapper);
        var csharpEmitter = new CSharpEmitter(Mapper);
        var desktopEmitter = new CSharpDesktopEmitter(Mapper);

        File.WriteAllText(Path.Combine(swiftDir, $"{outFolderName}.swift"), swiftEmitter.Emit(targetClasses, targetMethods, resolved));
        if (resolved is not null)
            File.WriteAllText(Path.Combine(swiftDir, "Package.swift"), swiftEmitter.EmitPackageSwift(resolved));

        File.WriteAllText(Path.Combine(kotlinDir, $"{outFolderName}.kt"), kotlinEmitter.Emit(targetClasses, targetMethods, resolved));
        if (resolved is not null)
            File.WriteAllText(Path.Combine(kotlinDir, "build.gradle.kts"), kotlinEmitter.EmitBuildGradleKts(resolved));

        File.WriteAllText(Path.Combine(csharpDir, $"{outFolderName}.g.cs"), csharpEmitter.Emit(targetClasses, targetMethods, resolved));

        File.WriteAllText(Path.Combine(desktopDir, $"{outFolderName}.g.cs"), desktopEmitter.Emit(targetClasses, targetMethods, resolved));
        File.WriteAllText(Path.Combine(desktopDir, $"{outFolderName}.csproj"), desktopEmitter.EmitCsproj(resolved));
        File.WriteAllText(Path.Combine(desktopDir, "SmallSharpDesktopRuntime.cs"), desktopEmitter.EmitDesktopRuntime(targetClasses, resolved));

        if (resolved is not null && resolved.ResolvedAssets.Count > 0)
        {
            var assetsSrcDir = Path.Combine(ProjectRoot, "Assets");
            var assetsDestDir = Path.Combine(baseOut, "Resources");
            Directory.CreateDirectory(assetsDestDir);
            foreach (var asset in resolved.ResolvedAssets)
            {
                var srcFile = Path.Combine(assetsSrcDir, asset);
                if (File.Exists(srcFile))
                    File.Copy(srcFile, Path.Combine(assetsDestDir, asset), overwrite: true);
            }
        }
    }

    public string EmitSwift()
    {
        var resolved = RefreshResolvedProject();
        var cls = resolved?.Classes ?? Classes.Where(c => c.SuperclassName != "SmallSharpProject").ToList();
        var mth = resolved?.Methods ?? AllMethods;
        return new SwiftEmitter(Mapper).Emit(cls, mth, resolved);
    }

    public string EmitKotlin()
    {
        var resolved = RefreshResolvedProject();
        var cls = resolved?.Classes ?? Classes.Where(c => c.SuperclassName != "SmallSharpProject").ToList();
        var mth = resolved?.Methods ?? AllMethods;
        return new KotlinEmitter(Mapper).Emit(cls, mth, resolved);
    }

    public string EmitCSharp()
    {
        var resolved = RefreshResolvedProject();
        var cls = resolved?.Classes ?? Classes.Where(c => c.SuperclassName != "SmallSharpProject").ToList();
        var mth = resolved?.Methods ?? AllMethods;
        return new CSharpEmitter(Mapper).Emit(cls, mth, resolved);
    }

    public string EmitCSharpDesktop()
    {
        var resolved = RefreshResolvedProject();
        var cls = resolved?.Classes ?? Classes.Where(c => c.SuperclassName != "SmallSharpProject").ToList();
        var mth = resolved?.Methods ?? AllMethods;
        return new CSharpDesktopEmitter(Mapper).Emit(cls, mth, resolved);
    }

    public string EmitCSharpDesktopRuntime()
    {
        var resolved = RefreshResolvedProject();
        var cls = resolved?.Classes ?? Classes.Where(c => c.SuperclassName != "SmallSharpProject").ToList();
        return new CSharpDesktopEmitter(Mapper).EmitDesktopRuntime(cls, resolved);
    }
}
