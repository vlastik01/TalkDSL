using St2Native.Core.AppIr;
using St2Native.Core.AppIrBridge;
using St2Native.Core.Emitters;
using St2Native.Core.Workspace;

/// <summary><c>appir-*</c> commands: TalkDSL/MAUI → AppIr, AppIr → TalkDSL / MAUI, validation and native emission.</summary>
internal static class AppIrCommands
{
    public const string Usage = """
        AppIr commands:
          appir-from-st   <talkdslProjectDir> [out.appir.json]
          appir-from-maui <mauiProjectDir> [outputDir] [--build]
          appir-to-st     <doc.appir.json> <outputDir>
          appir-to-maui   <doc.appir.json> <outputDir>
          appir-validate  <doc.appir.json>
          appir-emit      <doc.appir.json> <outputDir> [--standalone|--native-ui|--native-compose|--pure-native|--release|--arch mvu|viewmodel|udf]
          appir-schema    [out.schema.json]
        """;

    /// <summary>Runs the command when <paramref name="args"/> starts with an <c>appir-</c> verb; otherwise null.</summary>
    public static int? TryRun(string[] args)
    {
        if (args.Length == 0 || !args[0].StartsWith("appir-", StringComparison.Ordinal))
            return null;
        try
        {
            return args[0] switch
            {
                "appir-from-st" => FromSt(args),
                "appir-from-maui" => FromMaui(args),
                "appir-to-st" => ToSt(args),
                "appir-to-maui" => ToMaui(args),
                "appir-validate" => Validate(args),
                "appir-emit" => Emit(args),
                "appir-schema" => Schema(args),
                _ => Fail($"Unknown command '{args[0]}'.\n{Usage}")
            };
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Text.Json.JsonException)
        {
            Console.Error.WriteLine($"[appir] {ex.Message}");
            return 1;
        }
    }

    private static int FromSt(string[] args)
    {
        if (args.Length < 2) return Fail(Usage);
        var root = Path.GetFullPath(args[1]);
        if (!Directory.Exists(root)) return Fail($"Project directory not found: {root}");

        var doc = TalkDslToAppIr.LiftProject(root, out var report);
        var path = args.Length >= 3 ? Path.GetFullPath(args[2]) : MauiToAppIr.DefaultDocumentPath(root, doc);
        MauiToAppIr.Save(doc, path);
        PrintLift(doc, report, path);
        return 0;
    }

    private static int FromMaui(string[] args)
    {
        var positional = args.Skip(1).Where(a => a is not ("--build" or "-b")).ToList();
        if (positional.Count < 1) return Fail(Usage);
        var mauiDir = Path.GetFullPath(positional[0]);
        if (!Directory.Exists(mauiDir)) return Fail($"MAUI project directory not found: {mauiDir}");
        var outDir = positional.Count >= 2
            ? Path.GetFullPath(positional[1])
            : Path.Combine(Directory.GetParent(mauiDir)?.FullName ?? Directory.GetCurrentDirectory(), new DirectoryInfo(mauiDir).Name + "-TalkDSL");

        var result = MauiToAppIr.Migrate(mauiDir, outDir, buildNativeTargets: args.Contains("--build") || args.Contains("-b"));
        Console.WriteLine($"[appir] Migrated MAUI project '{result.Migration.ProjectName}' -> {result.Migration.OutputDirectory}");
        Console.WriteLine($"  Migration : {result.Migration.PagesMigrated} page(s), {result.Migration.CommandsMigrated} command(s), {result.Migration.GapCount} gap(s); validation {(result.Migration.ValidationSucceeded ? "PASSED" : "FAILED")}");
        var vms = result.Document.App?.ViewModels ?? new List<AppIrViewModel>();
        Console.WriteLine($"  MVVM      : {vms.Count} view model(s), {vms.Sum(v => v.Commands.Count)} command(s), {result.Document.App?.Update?.Actions.Count(a => a.EnabledWhen is not null) ?? 0} guard(s)");
        PrintLift(result.Document, result.Report, result.DocumentPath);
        return result.Migration.ValidationSucceeded ? 0 : 2;
    }

    private static int ToSt(string[] args)
    {
        if (args.Length < 3) return Fail(Usage);
        var docPath = Path.GetFullPath(args[1]);
        var written = AppIrPipeline.WriteTalkDsl(AppIrJson.Load(docPath), docPath, args[2], out _);
        Console.WriteLine($"[appir] Wrote {written.Count} TalkDSL file(s) to {Path.GetFullPath(args[2])}");
        return 0;
    }

    private static int ToMaui(string[] args)
    {
        if (args.Length < 3) return Fail(Usage);
        var docPath = Path.GetFullPath(args[1]);
        var result = AppIrPipeline.WriteMaui(AppIrJson.Load(docPath), docPath, args[2]);
        Console.WriteLine($"[appir] Wrote MAUI project {result.ProjectFile}");
        Console.WriteLine($"  TalkDSL : {result.TalkDslDirectory}");
        if (result.SupportFilesCopied > 0)
            Console.WriteLine($"  Copied {result.SupportFilesCopied} support file(s).");
        return 0;
    }

    private static int Validate(string[] args)
    {
        if (args.Length < 2) return Fail(Usage);
        var diags = AppIrPipeline.Validate(AppIrJson.Load(Path.GetFullPath(args[1])));
        foreach (var d in diags) Console.WriteLine(d);
        var errors = diags.Count(d => d.IsError);
        Console.WriteLine($"[appir] {errors} error(s), {diags.Count - errors} warning(s).");
        return errors > 0 ? 2 : 0;
    }

    private static int Emit(string[] args)
    {
        var mode = NativeEmissionMode.Existing;
        var arch = StandaloneArchitecture.Mvu;
        var nativeUi = false;
        var positional = new List<string>();
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--standalone": mode = NativeEmissionMode.Standalone; break;
                case "--native-ui":
                case "--native-compose":
                    nativeUi = true;
                    mode = NativeEmissionMode.NativeUi;
                    break;
                case "--pure-native": mode = NativeEmissionMode.PureNative; break;
                case "--release": mode = NativeEmissionMode.Release; break;
                case "--existing" or "--debug": mode = NativeEmissionMode.Existing; break;
                case "--arch" or "--architecture":
                    if (i + 1 >= args.Length || !StandaloneArchitectureHelpers.TryParse(args[++i], out arch))
                        return Fail("Usage: --arch mvu|viewmodel|udf");
                    if (!nativeUi)
                        mode = NativeEmissionMode.Standalone;
                    break;
                default: positional.Add(args[i]); break;
            }
        }
        if (nativeUi)
            mode = NativeEmissionMode.NativeUi;
        if (positional.Count < 2) return Fail(Usage);

        var docPath = Path.GetFullPath(positional[0]);
        var result = AppIrPipeline.Emit(AppIrJson.Load(docPath), docPath, positional[1], mode, arch);
        if (result.SupportFilesCopied > 0) Console.WriteLine($"[appir] Copied {result.SupportFilesCopied} support file(s).");
        Console.WriteLine(result.Summary);
        if (result.GeneratedDirectory is not null)
            Console.WriteLine($"[appir] Emitted native projects to: {result.GeneratedDirectory}");
        return 0;
    }

    private static int Schema(string[] args)
    {
        var schema = AppIrJsonSchema.Read();
        if (args.Length >= 2)
        {
            File.WriteAllText(Path.GetFullPath(args[1]), schema);
            Console.WriteLine($"[appir] Wrote {Path.GetFullPath(args[1])}");
        }
        else
            Console.Write(schema);
        return 0;
    }

    private static void PrintLift(AppIrDocument doc, AppIrLiftReport report, string path)
    {
        var app = doc.App;
        Console.WriteLine($"[appir] {doc.Name} ({doc.Pattern}) -> {path}");
        if (app is not null)
            Console.WriteLine($"  App       : {app.ClassName}: {app.State.Count} field(s), {app.Update?.Actions.Count ?? 0} action(s), {app.Views.Count} view(s)");
        Console.WriteLine($"  Structure : {report.StructuredMethods}/{report.Methods} method(s) structured, {report.RawActions} raw action(s), {report.RawExpressions} raw expression(s)");
        foreach (var note in report.Notes) Console.WriteLine($"    - {note}");
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}
