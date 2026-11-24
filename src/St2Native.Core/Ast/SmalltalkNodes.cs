namespace St2Native.Core.Ast;

public enum TargetPlatform
{
    Shared,
    iOS,
    Android,
    macOS,
    Windows,
    CSharp,
    CSharpDesktop
}

public class ClassNode
{
    public string Name { get; set; } = string.Empty;
    public string SuperclassName { get; set; } = "SmalltalkObject";
    public string PackageName { get; set; } = "Shared";
    public TargetPlatform Platform { get; set; } = TargetPlatform.Shared;
    public List<string> InstanceVariables { get; set; } = new();
    public List<string> ClassVariables { get; set; } = new();
    public string FilePath { get; set; } = string.Empty;
    public int StartLine { get; set; }
    public int StartOffset { get; set; }
    public int EndOffset { get; set; }
    public string RawSource { get; set; } = string.Empty;
    public List<MethodNode> Methods { get; set; } = new();

    public string GetDefinitionSource()
    {
        if (!string.IsNullOrWhiteSpace(RawSource))
            return RawSource;

        var ivars = string.Join(" ", InstanceVariables);
        var cvars = string.Join(" ", ClassVariables);
        return $"{SuperclassName} subclass: #{Name}\n" +
               $"    instanceVariableNames: '{ivars}'\n" +
               $"    classVariableNames: '{cvars}'.";
    }
}

public class MethodNode
{
    public string ClassName { get; set; } = string.Empty;
    public bool IsClassSide { get; set; }
    public string Selector { get; set; } = string.Empty;
    public List<string> Parameters { get; set; } = new();
    public string Protocol { get; set; } = "as yet unclassified";
    public List<string> Temporaries { get; set; } = new();
    public string BodySource { get; set; } = string.Empty;
    public string RawSource { get; set; } = string.Empty;
    public TargetPlatform Platform { get; set; } = TargetPlatform.Shared;
    public string PackageName { get; set; } = "Shared";
    public string FilePath { get; set; } = string.Empty;
    public int StartLine { get; set; }
    public int StartOffset { get; set; }
    public int EndOffset { get; set; }
}
