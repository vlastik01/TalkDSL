using St2Native.Core.Interpreter;
using St2Native.Core.Workspace;

if (args.Length >= 3 && args[0] == "eval")
{
    bool trace = false;
    int offset = 1;
    if (args[offset] == "--trace")
    {
        trace = true;
        offset++;
    }

    if (args.Length < offset + 2)
    {
        Console.Error.WriteLine("Usage: st2native eval [--trace] <projectDir> \"<expression>\"");
        return 1;
    }

    var evalWs = new SmalltalkWorkspace(args[offset]);
    evalWs.Interpreter.Debugger.TranscriptWritten += text => Console.Write(text);
    if (trace)
    {
        evalWs.Interpreter.Debugger.TraceEnabled = true;
        evalWs.Interpreter.Debugger.TraceLogged += line => Console.Error.WriteLine($"[trace] {line}");
    }

    var result = evalWs.Interpreter.Evaluate(args[offset + 1]);
    Console.WriteLine(SmalltalkInterpreter.FormatValue(result));
    return 0;
}

var samplePath = args.Length > 0 ? args[0] : FindSampleAppDirectory();
if (!Directory.Exists(samplePath))
{
    Console.Error.WriteLine($"Project directory not found: {samplePath}");
    return 1;
}

var workspace = new SmalltalkWorkspace(samplePath);
if (args.Length >= 2)
{
    var chosen = workspace.DiscoveredProjects.FirstOrDefault(p =>
        string.Equals(p.Name, args[1], StringComparison.OrdinalIgnoreCase) ||
        string.Equals(p.ProjectClassName, args[1], StringComparison.OrdinalIgnoreCase));
    if (chosen is not null)
        workspace.ActiveProject = chosen;
}

workspace.RebuildAllTargets();

if (workspace.LastResolvedSpec is { } spec)
{
    Console.WriteLine(spec.BuildSummaryReport());
    Console.WriteLine($"Emitted native projects to: {Path.Combine(workspace.ProjectRoot, "Generated", spec.Definition.Name)}");
}
else
{
    Console.WriteLine($"[st2native] Built all {workspace.Classes.Count} workspace classes.");
}
return 0;

static string FindSampleAppDirectory()
{
    var dir = Directory.GetCurrentDirectory();
    while (dir is not null)
    {
        var candidate = Path.Combine(dir, "SampleApp");
        if (Directory.Exists(candidate)) return candidate;
        dir = Directory.GetParent(dir)?.FullName;
    }
    return "SampleApp";
}
