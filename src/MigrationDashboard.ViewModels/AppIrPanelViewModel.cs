using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using St2Native.Core.AppIr;
using St2Native.Core.AppIrBridge;
using St2Native.Core.Emitters;
using St2Native.Core.Migration.Xamarin;

namespace MigrationDashboard.ViewModels;

public sealed record AppIrRow(string Name, string Detail);

/// <summary>
/// AppIr tab: lift a TalkDSL or MAUI project into an AppIr document, inspect and validate it, print it back to
/// TalkDSL and emit native code. Mirrors the <c>appir-*</c> CLI commands.
/// </summary>
public sealed partial class AppIrPanelViewModel : ObservableObject
{
    private readonly IDashboardHost _host;
    private readonly Action<string> _log;

    public AppIrPanelViewModel(IDashboardHost host, Action<string> log)
    {
        _host = host;
        _log = log;
    }

    public IReadOnlyList<NativeEmissionMode> EmissionModes { get; } = Enum.GetValues<NativeEmissionMode>();
    public IReadOnlyList<StandaloneArchitecture> Architectures { get; } = Enum.GetValues<StandaloneArchitecture>();

    // Source

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTalkDslSource))]
    [NotifyCanExecuteChangedFor(nameof(LiftCommand))]
    private bool _isMauiSource;

    public bool IsTalkDslSource
    {
        get => !IsMauiSource;
        set => IsMauiSource = !value;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LiftCommand))]
    private string _sourceDirectory = "";

    /// <summary>MAUI source only: where the intermediate TalkDSL project (and the document) are written.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LiftCommand))]
    private string _mauiTalkDslDirectory = "";

    partial void OnSourceDirectoryChanged(string value)
    {
        if (IsMauiSource && string.IsNullOrWhiteSpace(MauiTalkDslDirectory) && !string.IsNullOrWhiteSpace(value))
            MauiTalkDslDirectory = value.TrimEnd('/', '\\') + "-TalkDSL";
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LiftCommand), nameof(LoadDocumentCommand), nameof(ValidateCommand), nameof(WriteTalkDslCommand), nameof(WriteMauiCommand), nameof(EmitCommand))]
    private bool _isBusy;

    private bool CanLift() => !IsBusy && Directory.Exists(SourceDirectory) && (!IsMauiSource || !string.IsNullOrWhiteSpace(MauiTalkDslDirectory));

    [RelayCommand(CanExecute = nameof(CanLift))]
    private async Task Lift()
    {
        var source = SourceDirectory;
        var maui = IsMauiSource;
        var talkDslOut = MauiTalkDslDirectory;
        _log(maui ? $"AppIr: migrating MAUI {source} → {talkDslOut}" : $"AppIr: lifting TalkDSL {source}");
        IsBusy = true;
        try
        {
            var (doc, report, path) = await Task.Run(() =>
            {
                if (maui)
                {
                    var r = MauiToAppIr.Migrate(source, talkDslOut);
                    return (r.Document, r.Report, r.DocumentPath);
                }
                var d = TalkDslToAppIr.LiftProject(source, out var rep);
                var p = MauiToAppIr.DefaultDocumentPath(source, d);
                MauiToAppIr.Save(d, p);
                return (d, rep, p);
            });
            DocumentPath = path;
            SetDocument(doc);
            LiftNotes.Clear();
            foreach (var note in report.Notes) LiftNotes.Add(note);
            _log($"AppIr: {report.StructuredMethods}/{report.Methods} method(s) structured, {report.RawActions} raw action(s), {report.RawExpressions} raw expression(s) → {path}");
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            _log("AppIr: lift failed: " + ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Hands a finished Xamarin → MAUI migration to the AppIr tab as a MAUI source.</summary>
    public bool UseMigratedMauiApp(XamarinMigrationResult result)
    {
        var appDir = MauiAppDirectory(result);
        if (appDir is null)
        {
            _log("AppIr: no MAUI app project found in the migrated output.");
            return false;
        }
        IsMauiSource = true;
        MauiTalkDslDirectory = result.OutputDirectory.TrimEnd('/', '\\') + "-TalkDSL";
        SourceDirectory = appDir;
        _log($"AppIr: source set to migrated MAUI app {appDir}");
        return true;
    }

    /// <summary>The migrated project that holds the app's XAML (App.xaml); falls back to the Android head.</summary>
    public static string? MauiAppDirectory(XamarinMigrationResult result)
    {
        var projects = result.Files
            .Where(f => f.OutputPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetDirectoryName(Path.Combine(result.OutputDirectory, f.OutputPath))!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return projects.FirstOrDefault(dir => File.Exists(Path.Combine(dir, "App.xaml")))
               ?? (MauiDeployCommand.ProjectFor(result, SmalltalkBrowser.Deploy.DeployTargetOs.Android) is { } android ? Path.GetDirectoryName(android) : null);
    }

    // Document

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadDocumentCommand), nameof(OpenDocumentCommand), nameof(ExportSchemaCommand))]
    private string _documentPath = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ValidateCommand), nameof(WriteTalkDslCommand), nameof(WriteMauiCommand), nameof(EmitCommand))]
    private AppIrDocument? _document;

    [ObservableProperty]
    private string _documentSummary = "No AppIr document loaded.";

    [ObservableProperty]
    private string _documentJson = "";

    public ObservableCollection<AppIrRow> StateRows { get; } = new();
    public ObservableCollection<AppIrRow> ActionRows { get; } = new();
    public ObservableCollection<AppIrRow> ViewRows { get; } = new();
    public ObservableCollection<AppIrRow> ViewModelRows { get; } = new();
    public ObservableCollection<string> LiftNotes { get; } = new();

    private bool HasDocumentPath() => !IsBusy && File.Exists(DocumentPath);

    [RelayCommand(CanExecute = nameof(HasDocumentPath))]
    private void LoadDocument()
    {
        try
        {
            SetDocument(AppIrJson.Load(DocumentPath));
            LiftNotes.Clear();
            _log($"AppIr: loaded {DocumentPath}");
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            _log("AppIr: load failed: " + ex.Message);
        }
    }

    private bool DocumentFileExists() => File.Exists(DocumentPath);

    [RelayCommand(CanExecute = nameof(DocumentFileExists))]
    private void OpenDocument() => _host.OpenFile(DocumentPath);

    [RelayCommand(CanExecute = nameof(DocumentFileExists))]
    private void ExportSchema()
    {
        var path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(DocumentPath))!, MauiToAppIr.SchemaFileName);
        File.WriteAllText(path, AppIrJsonSchema.Read());
        _log($"AppIr: wrote {path}");
    }

    private void SetDocument(AppIrDocument doc)
    {
        Document = doc;
        DocumentJson = AppIrJson.Serialize(doc);
        StateRows.Clear();
        ActionRows.Clear();
        ViewRows.Clear();
        ViewModelRows.Clear();
        Diagnostics.Clear();
        ValidationSummary = "";

        var app = doc.App;
        if (app is null)
        {
            DocumentSummary = $"{doc.Name} ({doc.Pattern}): no MVU app class; {doc.Files.Count} file(s) kept verbatim.";
            return;
        }
        foreach (var f in app.State)
            StateRows.Add(new AppIrRow(f.Name, f.Type ?? "unknown type"));
        foreach (var a in app.Update?.Actions ?? new List<AppIrAction>())
            ActionRows.Add(new AppIrRow(a.Name, DescribeBlock(a.Body) + (a.EnabledWhen is null ? "" : " · guarded")));
        foreach (var v in app.Views)
            ViewRows.Add(new AppIrRow(v.Name, v.Root is AppIrWidgetExpr w ? w.Widget : v.Root.GetType().Name.Replace("AppIr", "").Replace("Expr", "")));
        foreach (var vm in app.ViewModels)
            ViewModelRows.Add(new AppIrRow(vm.Name, $"{(vm.Page is null ? "" : vm.Page + " · ")}{vm.Properties.Count} propert{(vm.Properties.Count == 1 ? "y" : "ies")}, {vm.Commands.Count} command(s)"));
        DocumentSummary = $"{doc.Name} ({doc.Pattern}) · {app.ClassName}: {app.State.Count} field(s), {app.Update?.Actions.Count ?? 0} action(s), {app.Views.Count} view(s), {app.ViewModels.Count} view model(s)";
    }

    private static string DescribeBlock(AppIrOpBlock block) => block.Style switch
    {
        "raw" => "TalkDSL (raw)",
        _ => block.Ops.Count == 0 ? "no change" : string.Join(", ", block.Ops.Select(DescribeOp))
    };

    private static string DescribeOp(AppIrOp op) => op switch
    {
        AppIrSetOp s => "set " + s.Field,
        AppIrToggleOp t => "toggle " + t.Field,
        AppIrAddOp a => "add to " + a.Field,
        AppIrRemoveAtOp r => "remove from " + r.Field,
        AppIrWhenOp w => $"when (then: {DescribeBlock(w.Then)}; else: {DescribeBlock(w.Else)})",
        AppIrEffectOp e => "effect" + (e.Primitives is { Count: > 0 } p ? " " + string.Join(", ", p) : ""),
        _ => "raw"
    };

    // Validate

    public ObservableCollection<AppIrDiagnostic> Diagnostics { get; } = new();

    [ObservableProperty]
    private string _validationSummary = "";

    private bool HasDocument() => !IsBusy && Document is not null;

    [RelayCommand(CanExecute = nameof(HasDocument))]
    private void Validate()
    {
        Diagnostics.Clear();
        var diags = AppIrPipeline.Validate(Document!);
        foreach (var d in diags) Diagnostics.Add(d);
        var errors = diags.Count(d => d.IsError);
        ValidationSummary = $"{errors} error(s), {diags.Count - errors} warning(s)";
        _log("AppIr: validation " + ValidationSummary);
    }

    // TalkDSL & native output

    [ObservableProperty]
    private string _talkDslOutputDirectory = "";

    [ObservableProperty]
    private string _mauiOutputDirectory = "";

    [ObservableProperty]
    private string _mauiProjectFile = "";

    [ObservableProperty]
    private string _emitOutputDirectory = "";

    [ObservableProperty]
    private NativeEmissionMode _selectedEmissionMode = NativeEmissionMode.Existing;

    [ObservableProperty]
    private StandaloneArchitecture _selectedArchitecture = StandaloneArchitecture.Mvu;

    [ObservableProperty]
    private string _generatedDirectory = "";

    partial void OnSelectedArchitectureChanged(StandaloneArchitecture value)
    {
        if (value != StandaloneArchitecture.Mvu)
            SelectedEmissionMode = NativeEmissionMode.Standalone;
    }

    [RelayCommand(CanExecute = nameof(HasDocument))]
    private void WriteMaui()
    {
        if (string.IsNullOrWhiteSpace(MauiOutputDirectory))
        {
            _log("AppIr: choose a MAUI output folder first.");
            return;
        }
        try
        {
            var result = AppIrPipeline.WriteMaui(Document!, DocumentPath, MauiOutputDirectory);
            MauiProjectFile = result.ProjectFile;
            _log($"AppIr: wrote MAUI project {result.ProjectFile}");
            _log($"AppIr: TalkDSL runtime project {result.TalkDslDirectory}");
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            _log("AppIr: writing MAUI failed: " + ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(HasDocument))]
    private void WriteTalkDsl()
    {
        if (string.IsNullOrWhiteSpace(TalkDslOutputDirectory))
        {
            _log("AppIr: choose a TalkDSL output folder first.");
            return;
        }
        try
        {
            var written = AppIrPipeline.WriteTalkDsl(Document!, DocumentPath, TalkDslOutputDirectory, out var copied);
            _log($"AppIr: wrote {written.Count} TalkDSL file(s) and {copied} support file(s) to {Path.GetFullPath(TalkDslOutputDirectory)}");
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            _log("AppIr: writing TalkDSL failed: " + ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(HasDocument))]
    private async Task Emit()
    {
        if (string.IsNullOrWhiteSpace(EmitOutputDirectory))
        {
            _log("AppIr: choose a native output folder first.");
            return;
        }
        var doc = Document!;
        var docPath = DocumentPath;
        var outDir = EmitOutputDirectory;
        var mode = SelectedEmissionMode;
        var arch = SelectedArchitecture;
        _log($"AppIr: emitting {mode}{(mode == NativeEmissionMode.Standalone ? " / " + arch : "")} → {outDir}");
        IsBusy = true;
        try
        {
            var result = await Task.Run(() => AppIrPipeline.Emit(doc, docPath, outDir, mode, arch));
            foreach (var line in result.Summary.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                _log(line.TrimEnd('\r'));
            GeneratedDirectory = result.GeneratedDirectory ?? "";
            _log(result.GeneratedDirectory is null ? "AppIr: emit finished without a project spec." : $"AppIr: native projects in {result.GeneratedDirectory}");
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            _log("AppIr: emit failed: " + ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private static bool IsExpected(Exception ex)
        => ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or DirectoryNotFoundException or ArgumentException;
}
