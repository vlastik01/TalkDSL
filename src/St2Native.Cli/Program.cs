using St2Native.Core.Emitters;
using St2Native.Core.Interpreter;
using St2Native.Core.Migration.Maui;
using St2Native.Core.Migration.Xamarin;
using St2Native.Core.Workspace;

if (AppIrCommands.TryRun(args) is { } appIrExitCode)
    return appIrExitCode;

if (args.Length >= 1 && args[0] == "migrate-maui")
{
    var positional = new List<string>();
    bool buildTargets = false;
    for (int i = 1; i < args.Length; i++)
    {
        if (args[i] is "--build" or "-b")
            buildTargets = true;
        else
            positional.Add(args[i]);
    }

    if (positional.Count < 1)
    {
        Console.Error.WriteLine("Usage: st2native migrate-maui <mauiProjectDir> [outputDir] [--build]");
        return 1;
    }

    var mauiDir = Path.GetFullPath(positional[0]);
    if (!Directory.Exists(mauiDir))
    {
        Console.Error.WriteLine($"MAUI project directory not found: {mauiDir}");
        return 1;
    }

    var outDir = positional.Count >= 2
        ? Path.GetFullPath(positional[1])
        : Path.Combine(
            Directory.GetParent(mauiDir)?.FullName ?? Directory.GetCurrentDirectory(),
            new DirectoryInfo(mauiDir).Name + "-TalkDSL");

    var result = MauiMigrator.Migrate(mauiDir, outDir, buildNativeTargets: buildTargets);

    Console.WriteLine($"[st2native] Migrated MAUI project '{result.ProjectName}' -> {result.OutputDirectory}");
    Console.WriteLine($"  Entry MVU class : {result.EntryClassName}");
    Console.WriteLine($"  Project manifest: {result.ProjectManifestClassName}");
    Console.WriteLine($"  Summary         : {result.PagesMigrated} page(s), {result.PropertiesMigrated} prop(s), {result.CommandsMigrated} command(s), {result.WidgetsMapped} widget(s)");
    Console.WriteLine($"  Diagnostics     : {result.GapCount} gap(s), {result.WarningCount} warning(s), {result.InfoCount} info");
    Console.WriteLine($"  Validation      : {(result.ValidationSucceeded ? "PASSED" : $"FAILED ({result.ValidationError})")}");
    if (result.RouteApplies)
    {
        Console.WriteLine($"  Flyout route    : {result.ClassifiedMode} -> {result.RouteMode} ({(result.Promoted ? "promoted" : "not promoted")})");
        foreach (var reason in result.RouteReasons)
            Console.WriteLine($"    - {reason}");
        foreach (var error in result.GateErrors)
            Console.WriteLine($"    ! {error}");
        if (!string.IsNullOrWhiteSpace(result.RouteReportPath))
            Console.WriteLine($"  Route audit     : {result.RouteReportPath}");
    }
    Console.WriteLine($"  Report          : {result.ReportPath}");
    if ((buildTargets || result.RouteApplies) && result.EmissionGatePassed)
    {
        Console.WriteLine($"  Native targets  : {Path.Combine(result.OutputDirectory, "Generated", result.ProjectName)}");
    }

    if (result.Promoted)
        return 0;
    return result.EscalatedToAgent ? 3 : 2;
}

if (args.Length >= 1 && args[0] == "migrate-xamarin")
{
    var positional = new List<string>();
    var layout = XamarinProjectLayout.SingleProject;
    for (int i = 1; i < args.Length; i++)
    {
        if (args[i] == "--layout" && i + 1 < args.Length)
        {
            var value = args[++i];
            if (value is "multi" or "multi-project")
                layout = XamarinProjectLayout.MultiProject;
            else if (value is not ("single" or "single-project"))
            {
                Console.Error.WriteLine($"Unknown layout '{value}'. Use single or multi.");
                return 1;
            }
        }
        else
            positional.Add(args[i]);
    }

    if (positional.Count < 2)
    {
        Console.Error.WriteLine("Usage: st2native migrate-xamarin <xamarinSolutionDir> <outputDir> [--layout single|multi]");
        return 1;
    }

    try
    {
        var migration = XamarinMigrator.Migrate(positional[0], positional[1], new XamarinMigrationOptions(layout));
        Console.WriteLine($"[st2native] Migrated Xamarin.Forms app '{migration.AppName}' -> {migration.OutputDirectory}");
        Console.WriteLine($"  Layout   : {migration.Layout}");
        Console.WriteLine($"  Solution : {migration.SolutionPath}");
        foreach (var action in Enum.GetValues<MigrationFileAction>())
            Console.WriteLine($"  {action,-17}: {migration.Files.Count(f => f.Action == action)} file(s)");
        Console.WriteLine($"  Gaps     : {migration.Gaps.Count} ({migration.GapsDirectory})");
        Console.WriteLine($"  Report   : {migration.ReportPath}");
        return 0;
    }
    catch (Exception ex) when (ex is InvalidOperationException or DirectoryNotFoundException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args.Length >= 1 && args[0] == "host-parity")
{
    var start = args.Length >= 2 && !args[1].EndsWith(".md", StringComparison.OrdinalIgnoreCase)
        ? Path.GetFullPath(args[1])
        : Directory.GetCurrentDirectory();
    var repo = HostParityReport.TryFindRepoRoot(start)
        ?? HostParityReport.TryFindRepoRoot(AppContext.BaseDirectory);
    if (repo is null)
    {
        Console.Error.WriteLine("TalkDSL repo not found (looked for src/St2Native.Core/Emitters/SwiftEmitter.cs).");
        return 1;
    }

    var rows = HostParityReport.Evaluate(repo);
    var report = HostParityReport.Format(rows);
    var reportPath = args.Length >= 2 && args[^1].EndsWith(".md", StringComparison.OrdinalIgnoreCase)
        ? Path.GetFullPath(args[^1])
        : Path.Combine(repo, "HostParityGaps.md");
    File.WriteAllText(reportPath, report);
    Console.Write(report);
    Console.WriteLine($"Report: {reportPath}");
    return rows.Any(r => r.IsGap) ? 2 : 0;
}

if (args.Length >= 3 && args[0] == "publish-blazor-wasm")
{
    var mauiDir = Path.GetFullPath(args[1]);
    var outDir = Path.GetFullPath(args[2]);
    if (!Directory.Exists(mauiDir))
    {
        Console.Error.WriteLine($"MAUI project directory not found: {mauiDir}");
        return 1;
    }

    var project = MauiProjectScanner.Scan(mauiDir);
    var diags = new List<MauiMigrationDiagnostic>();
    var ok = MauiBlazorWasmPublisher.TryPublishToAssets(mauiDir, outDir, project, diags);
    foreach (var d in diags)
        Console.Error.WriteLine($"[{d.Severity}] {d.Message}");
    if (!ok)
    {
        Console.Error.WriteLine("[st2native] Blazor WebAssembly publish produced no bundle.");
        return 2;
    }
    Console.WriteLine($"[st2native] Published Blazor WebAssembly bundle -> {Path.Combine(outDir, "Assets", "blazor")}");
    return 0;
}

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

var emissionMode = NativeEmissionMode.Existing;
var standaloneArch = StandaloneArchitecture.Mvu;
var nativeUi = false;
var positionalArgs = new List<string>();
for (var i = 0; i < args.Length; i++)
{
    var arg = args[i];
    if (arg is "--pure-native")
        emissionMode = NativeEmissionMode.PureNative;
    else if (arg is "--release")
        emissionMode = NativeEmissionMode.Release;
    else if (arg is "--standalone")
        emissionMode = NativeEmissionMode.Standalone;
    else if (arg is "--native-ui" or "--native-compose")
    {
        nativeUi = true;
        emissionMode = NativeEmissionMode.NativeUi;
    }
    else if (arg is "--existing" or "--debug")
        emissionMode = NativeEmissionMode.Existing;
    else if (arg is "--arch" or "--architecture")
    {
        if (i + 1 >= args.Length)
        {
            Console.Error.WriteLine("Usage: --arch mvu|viewmodel|udf");
            return 1;
        }
        i++;
        if (!StandaloneArchitectureHelpers.TryParse(args[i], out standaloneArch))
        {
            Console.Error.WriteLine($"Unknown architecture '{args[i]}'. Use mvu, viewmodel, or udf.");
            return 1;
        }
        // Choosing an arch implies Standalone handoff unless NativeUI was requested.
        if (!nativeUi)
            emissionMode = NativeEmissionMode.Standalone;
    }
    else
        positionalArgs.Add(arg);
}

if (nativeUi)
    emissionMode = NativeEmissionMode.NativeUi;

var samplePath = positionalArgs.Count > 0 ? positionalArgs[0] : FindSampleAppDirectory();
if (!Directory.Exists(samplePath))
{
    Console.Error.WriteLine($"Project directory not found: {samplePath}");
    return 1;
}

var workspace = new SmalltalkWorkspace(samplePath)
{
    EmissionMode = emissionMode,
    StandaloneArchitecture = standaloneArch
};
Console.WriteLine($"[st2native] EmissionMode = {workspace.EmissionMode}");
if (emissionMode == NativeEmissionMode.Standalone)
{
    Console.WriteLine("[st2native] Standalone applies to this whole workspace (any entry project).");
    Console.WriteLine($"[st2native] StandaloneArchitecture = {workspace.StandaloneArchitecture}");
}
if (emissionMode is NativeEmissionMode.NativeUi or NativeEmissionMode.NativeCompose)
{
    Console.WriteLine("[st2native] NativeUI applies to the Android Compose host and the iOS SwiftUI host.");
    Console.WriteLine($"[st2native] NativeUiArchitecture = {workspace.StandaloneArchitecture}");
}

if (positionalArgs.Count >= 2)
{
    var chosen = workspace.DiscoveredProjects.FirstOrDefault(p =>
        string.Equals(p.Name, positionalArgs[1], StringComparison.OrdinalIgnoreCase) ||
        string.Equals(p.ProjectClassName, positionalArgs[1], StringComparison.OrdinalIgnoreCase));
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
    return Path.Combine(Directory.GetCurrentDirectory(), "SampleApp");
}
