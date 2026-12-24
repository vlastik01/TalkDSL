using MigrationDashboard.ViewModels;
using TalkDSL.Shared.Desktop;
using St2Native.Core.Migration.Xamarin;
using Xunit;

namespace St2Native.Core.Tests;

public sealed class MigrationDashboardViewModelTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "migration-dashboard-" + Guid.NewGuid().ToString("N"));
    private readonly string _source;
    private readonly FakeHost _host = new();
    private readonly FakeDevices _devices = new();
    private readonly FakeProcesses _processes = new();

    public MigrationDashboardViewModelTests()
    {
        _source = Path.Combine(_root, "src");
        XamarinFixture.WriteTo(_source);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private MigrationDashboardViewModel CreateMigrated(bool multi = false, string outName = "out")
    {
        var vm = new MigrationDashboardViewModel(_host, _devices, _processes)
        {
            SourceDirectory = _source,
            OutputDirectory = Path.Combine(_root, outName),
            IsMultiProject = multi,
        };
        Assert.True(vm.MigrateCommand.CanExecute(null));
        vm.MigrateCommand.Execute(null);
        return vm;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MigrationDashboard_migrates_both_layouts(bool multi)
    {
        var vm = CreateMigrated(multi);
        Assert.NotNull(vm.Result);
        Assert.Equal(multi ? XamarinProjectLayout.MultiProject : XamarinProjectLayout.SingleProject, vm.Result!.Layout);
        Assert.Equal(vm.Result.Files.Count, vm.ManifestRows.Count);
        Assert.Equal(vm.Result.Gaps.Count, vm.Gaps.Count);
        Assert.Contains("Contoso.Notes", vm.Summary);
        Assert.Equal([DeployTargetOs.Android, DeployTargetOs.iOS], vm.DeployTargets);
        Assert.NotEmpty(vm.LogLines);
    }

    [Fact]
    public void Migrate_requires_both_folders_and_reports_failures_in_the_log()
    {
        var vm = new MigrationDashboardViewModel(_host, _devices, _processes);
        Assert.False(vm.MigrateCommand.CanExecute(null));

        var empty = Path.Combine(_root, "empty");
        Directory.CreateDirectory(empty);
        vm.SourceDirectory = empty;
        vm.OutputDirectory = Path.Combine(_root, "out");
        vm.MigrateCommand.Execute(null);
        Assert.Null(vm.Result);
        Assert.StartsWith("Migration failed:", vm.Summary);
        Assert.Contains(vm.LogLines, l => l.StartsWith("Migration failed:"));
    }

    [Fact]
    public void Selecting_a_converted_file_shows_a_unified_diff()
    {
        var vm = CreateMigrated();
        vm.SelectedRow = vm.ManifestRows.Single(r => r.SourcePath == "Contoso.Notes/ViewModels/MainViewModel.cs");
        Assert.Contains("--- Xamarin/Contoso.Notes/ViewModels/MainViewModel.cs", vm.DiffText);
        Assert.Contains("-using Xamarin.Forms;", vm.DiffText);
        Assert.Contains("+using Microsoft.Maui.Controls;", vm.DiffText);
        Assert.DoesNotContain("-    public class MainViewModel", vm.DiffText);

        vm.SelectedRow = vm.ManifestRows.Single(r => r.SourcePath == "Contoso.Notes/Models/Note.cs");
        Assert.StartsWith("Copied unchanged:", vm.DiffText);

        vm.SelectedRow = vm.ManifestRows.First(r => r.OutputPath.EndsWith("MauiProgram.cs"));
        Assert.StartsWith("New file:", vm.DiffText);
    }

    [Fact]
    public void Show_resolved_filters_gaps_after_a_gap_file_is_marked_resolved()
    {
        var vm = CreateMigrated();
        var total = vm.Gaps.Count;
        var renderer = vm.Gaps.Single(g => g.Category == "Renderer");
        Assert.False(renderer.IsResolved);
        File.WriteAllText(renderer.FilePath, File.ReadAllText(renderer.FilePath).Replace("- **Status:** Open", "- **Status:** Resolved"));

        vm.ReloadGapsCommand.Execute(null);
        Assert.Equal(total - 1, vm.Gaps.Count);
        Assert.Equal($"{total - 1} open, 1 resolved", vm.GapSummary);

        vm.ShowResolved = true;
        Assert.Equal(total, vm.Gaps.Count);
        Assert.True(vm.Gaps.Single(g => g.Category == "Renderer").IsResolved);
    }

    [Fact]
    public async Task Gap_commands_copy_text_and_open_the_file()
    {
        var vm = CreateMigrated();
        Assert.False(vm.CopyWhatToDoCommand.CanExecute(null));

        vm.SelectedGap = vm.Gaps.Single(g => g.Category == "Renderer");
        Assert.Equal("RoundedEntryRenderer", vm.SelectedGap.Title);
        Assert.Equal("Contoso.Notes.Android/Renderers/RoundedEntryRenderer.cs", vm.SelectedGap.Source);

        await vm.CopyWhatToDoCommand.ExecuteAsync(null);
        Assert.StartsWith("Port it to a MAUI handler", _host.Clipboard);

        await vm.CopyAgentPromptCommand.ExecuteAsync(null);
        Assert.StartsWith("In the migrated .NET MAUI app (Contoso.Notes.Maui)", _host.Clipboard);
        Assert.DoesNotContain("```", _host.Clipboard);

        vm.OpenGapFileCommand.Execute(null);
        Assert.Equal(vm.SelectedGap.FilePath, _host.Opened);
    }

    [Theory]
    [InlineData(DeployTargetOs.Android, "dev-1", "build \"/p/App.csproj\" -t:Run -f net11.0-android -p:AdbTarget=\"-s dev-1\"")]
    [InlineData(DeployTargetOs.iOS, "00008030-ABC", "build \"/p/App.csproj\" -t:Run -f net11.0-ios -p:RuntimeIdentifier=ios-arm64 -p:_DeviceName=00008030-ABC")]
    [InlineData(DeployTargetOs.Mac, "local", "build \"/p/App.csproj\" -t:Run -f net11.0-maccatalyst")]
    [InlineData(DeployTargetOs.Windows, "local", "build \"/p/App.csproj\" -t:Run -f net11.0-windows10.0.19041.0")]
    public void Deploy_command_line_per_target(DeployTargetOs os, string device, string expected) =>
        Assert.Equal(expected, MauiDeployCommand.Arguments(os, "/p/App.csproj", device));

    [Fact]
    public void Deploy_uses_the_project_for_the_chosen_layout()
    {
        var single = CreateMigrated();
        Assert.EndsWith("Contoso.Notes/Contoso.Notes.csproj", MauiDeployCommand.ProjectFor(single.Result!, DeployTargetOs.iOS)!.Replace('\\', '/'));

        var multi = CreateMigrated(multi: true, outName: "out-multi");
        Assert.EndsWith("Contoso.Notes.Android/Contoso.Notes.Android.csproj", MauiDeployCommand.ProjectFor(multi.Result!, DeployTargetOs.Android)!.Replace('\\', '/'));
        Assert.EndsWith("Contoso.Notes.iOS/Contoso.Notes.iOS.csproj", MauiDeployCommand.ProjectFor(multi.Result!, DeployTargetOs.iOS)!.Replace('\\', '/'));
        Assert.Null(MauiDeployCommand.ProjectFor(multi.Result!, DeployTargetOs.Mac));
    }

    [Fact]
    public void Open_existing_reloads_a_migration_without_rewriting_its_files()
    {
        _devices.Android.Add(new DeployDevice(DeployTargetOs.Android, "emulator-5554", "Pixel emulator", IsOnline: true));
        var migrated = CreateMigrated();
        var marker = Path.Combine(migrated.Result!.OutputDirectory, "edited-after-migrate.txt");
        File.WriteAllText(marker, "keep me");

        var vm = new MigrationDashboardViewModel(_host, _devices, _processes) { SourceDirectory = _source, OutputDirectory = Path.Combine(_root, "out") };
        Assert.True(vm.OpenExistingCommand.CanExecute(null));
        Assert.True(vm.TryOpenExisting());

        Assert.True(File.Exists(marker));
        Assert.Equal(migrated.Result.OutputDirectory, vm.Result!.OutputDirectory);
        Assert.Equal(migrated.Result.Layout, vm.Result.Layout);
        Assert.Equal(migrated.ManifestRows.Count, vm.ManifestRows.Count);
        Assert.Equal(migrated.Gaps.Count, vm.Gaps.Count);
        Assert.Equal(DeployTargetOs.Android, vm.SelectedTarget);
        Assert.Equal("emulator-5554", vm.SelectedDevice!.Id);
        Assert.True(vm.DeployCommand.CanExecute(null));

        var missing = new MigrationDashboardViewModel(_host, _devices, _processes) { OutputDirectory = Path.Combine(_root, "nothing-here") };
        Assert.False(missing.TryOpenExisting());
        Assert.Null(missing.Result);
    }

    [Fact]
    public async Task Deploy_runs_dotnet_on_the_selected_device_and_logs_output()
    {
        _devices.Android.Add(new DeployDevice(DeployTargetOs.Android, "offline-1", "Offline phone", IsOnline: false));
        _devices.Android.Add(new DeployDevice(DeployTargetOs.Android, "emulator-5554", "Pixel emulator", IsOnline: true));
        var vm = CreateMigrated();

        Assert.Equal(DeployTargetOs.Android, vm.SelectedTarget);
        Assert.Equal("emulator-5554", vm.SelectedDevice!.Id);
        Assert.Contains("-f net11.0-android -p:AdbTarget=\"-s emulator-5554\"", vm.DeployCommandLine);
        Assert.True(vm.DeployCommand.CanExecute(null));

        await vm.DeployCommand.ExecuteAsync(null);
        var (file, args, dir) = Assert.Single(_processes.Runs);
        Assert.Equal("dotnet", file);
        Assert.Equal(vm.DeployCommandLine, "dotnet " + args);
        Assert.Equal(vm.Result!.OutputDirectory, dir);
        Assert.Contains("fake build output", vm.LogLines);
        Assert.Contains(vm.LogLines, l => l.StartsWith("Deploy to Pixel emulator finished."));
        Assert.False(vm.IsDeploying);

        vm.SelectedDevice = vm.Devices.Single(d => d.Id == "offline-1");
        Assert.False(vm.DeployCommand.CanExecute(null));
    }

    [Fact]
    public async Task AppIr_panel_lifts_validates_writes_and_emits_a_talkdsl_project()
    {
        var project = Path.Combine(_root, "errands");
        CopyProject(Path.Combine(RepoRoot(), "tutorials", "Errands"), project);
        var vm = new MigrationDashboardViewModel(_host, _devices, _processes);
        var panel = vm.AppIr;

        Assert.False(panel.LiftCommand.CanExecute(null));
        panel.SourceDirectory = project;
        Assert.True(panel.LiftCommand.CanExecute(null));
        await panel.LiftCommand.ExecuteAsync(null);

        Assert.NotNull(panel.Document);
        Assert.True(File.Exists(panel.DocumentPath));
        Assert.True(File.Exists(Path.Combine(project, "appir.schema.json")));
        Assert.Contains(panel.ActionRows, r => r.Name == "toggleMenu" && r.Detail == "toggle menuOpen");
        Assert.NotEmpty(panel.StateRows);
        Assert.Contains(panel.ViewRows, r => r.Name == "view:dispatch:");
        Assert.Contains("\"schema\": \"talkdsl.appir/1\"", panel.DocumentJson);

        panel.ValidateCommand.Execute(null);
        Assert.DoesNotContain(panel.Diagnostics, d => d.IsError);
        Assert.StartsWith("0 error(s)", panel.ValidationSummary);

        panel.TalkDslOutputDirectory = Path.Combine(_root, "errands-st");
        panel.WriteTalkDslCommand.Execute(null);
        Assert.True(File.Exists(Path.Combine(_root, "errands-st", "Shared", "Errands.st")));

        panel.MauiOutputDirectory = Path.Combine(_root, "errands-maui");
        panel.WriteMauiCommand.Execute(null);
        Assert.True(File.Exists(Path.Combine(_root, "errands-maui", "Errands.Maui.csproj")));
        Assert.True(File.Exists(Path.Combine(_root, "errands-maui", "TalkDsl", "Shared", "Errands.st")));
        Assert.Contains("UseMaui", File.ReadAllText(Path.Combine(_root, "errands-maui", "Errands.Maui.csproj")));
        Assert.Contains("TalkDslMauiPage", File.ReadAllText(Path.Combine(_root, "errands-maui", "App.xaml.cs")));

        panel.EmitOutputDirectory = Path.Combine(_root, "errands-native");
        panel.SelectedArchitecture = St2Native.Core.Emitters.StandaloneArchitecture.UdfReducer;
        Assert.Equal(St2Native.Core.Emitters.NativeEmissionMode.Standalone, panel.SelectedEmissionMode);
        await panel.EmitCommand.ExecuteAsync(null);
        Assert.True(Directory.Exists(panel.GeneratedDirectory), string.Join("\n", vm.LogLines));
        Assert.False(panel.IsBusy);

        panel.OpenDocumentCommand.Execute(null);
        Assert.Equal(panel.DocumentPath, _host.Opened);
    }

    [Fact]
    public void Continue_in_AppIr_hands_the_migrated_maui_app_to_the_AppIr_tab()
    {
        var vm = new MigrationDashboardViewModel(_host, _devices, _processes);
        Assert.False(vm.ContinueInAppIrCommand.CanExecute(null));

        vm = CreateMigrated();
        Assert.True(vm.ContinueInAppIrCommand.CanExecute(null));
        vm.ContinueInAppIrCommand.Execute(null);

        Assert.Equal(MigrationDashboardViewModel.AppIrTabIndex, vm.SelectedTabIndex);
        Assert.True(vm.AppIr.IsMauiSource);
        Assert.True(File.Exists(Path.Combine(vm.AppIr.SourceDirectory, "App.xaml")));
        Assert.EndsWith("-TalkDSL", vm.AppIr.MauiTalkDslDirectory);
        Assert.True(vm.AppIr.LiftCommand.CanExecute(null));
    }

    private static void CopyProject(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(from, file);
            if (rel.Replace('\\', '/').Split('/').Any(p => p is "Generated" or "bin" or "obj" || p.StartsWith('.'))) continue;
            var dest = Path.Combine(to, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest);
        }
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TalkDSL.sln")))
                return dir.FullName;
        }
        throw new InvalidOperationException("TalkDSL.sln not found above " + AppContext.BaseDirectory);
    }

    private sealed class FakeHost : IDashboardHost
    {
        public string? Clipboard { get; private set; }
        public string? Opened { get; private set; }

        public Task SetClipboardTextAsync(string text)
        {
            Clipboard = text;
            return Task.CompletedTask;
        }

        public void OpenFile(string path) => Opened = path;

        public void Post(Action action) => action();
    }

    private sealed class FakeDevices : IDeviceProvider
    {
        public List<DeployDevice> Android { get; } = new();

        public IReadOnlyList<DeployDevice> ListDevices(DeployTargetOs os) =>
            os == DeployTargetOs.Android ? Android : Array.Empty<DeployDevice>();
    }

    private sealed class FakeProcesses : IProcessRunner
    {
        public List<(string File, string Args, string Dir)> Runs { get; } = new();

        public Task<int> RunAsync(string fileName, string arguments, string workingDirectory, Action<string> onLine, CancellationToken cancellationToken)
        {
            Runs.Add((fileName, arguments, workingDirectory));
            onLine("fake build output");
            return Task.FromResult(0);
        }
    }
}
