using System.Collections.Concurrent;
using System.ComponentModel;
using System.Net;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit.Rendering;
using TalkDSL.Studio.ViewModels;
using St2Native.Core.Designer;
using St2Native.Core.Interpreter;
using St2Native.Core.Migration.Maui;
using St2Native.Core.Workspace;

namespace TalkDSL.Studio;

sealed class BreakpointLineRenderer : IBackgroundRenderer
{
    private readonly HashSet<int> _lines = new();
    public KnownLayer Layer => KnownLayer.Background;

    public void SetLines(IReadOnlyList<int> lines)
    {
        _lines.Clear();
        foreach (var line in lines)
            _lines.Add(line);
    }

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        var document = textView.Document;
        if (document is null || _lines.Count == 0)
            return;

        var brush = new SolidColorBrush(Color.FromArgb(64, 243, 139, 168));
        foreach (var lineNo in _lines)
        {
            if (lineNo < 1 || lineNo > document.LineCount)
                continue;
            var line = document.GetLineByNumber(lineNo);
            foreach (var rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, line))
                drawingContext.DrawRectangle(brush, null, rect);
        }
    }
}

public partial class MainWindow : Window
{
    private readonly CancellationTokenSource _lifetimeCts = new();
    private readonly List<LiveDesktopAppWindow> _liveWindows = new();
    private readonly List<WebSocket> _connectedDevices = new();
    private readonly object _socketLock = new();
    private bool _autoLiveLaunched;
    private HttpListener? _inspectorListener;
    private volatile bool _isClosed;
    private SystemBrowserViewModel? _boundVm;
    private PropertyChangedEventHandler? _vmPropChangedHandler;
    private Action? _vmDebuggerActivatedHandler;
    private StSourceWatcher? _sourceWatcher;

    public MainWindow()
    {
        InitializeComponent();

        Closed += (_, _) =>
        {
            _isClosed = true;
            _lifetimeCts.Cancel();
            try { _inspectorListener?.Stop(); } catch { /* listener already stopped */ }
            if (DataContext is SystemBrowserViewModel vm)
                vm.Workspace.Interpreter.Debugger.RequestShutdown();
            foreach (var win in _liveWindows.ToList())
                win.Close();
            _liveWindows.Clear();
            _sourceWatcher?.Dispose();
            _sourceWatcher = null;
        };

        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);

        SmalltalkEditor.TextArea.TextView.BackgroundRenderers.Add(_breakpointRenderer);
        TalkDslIntelliSense.Attach(SmalltalkEditor, () => DataContext as SystemBrowserViewModel);
        if (DataContext is SystemBrowserViewModel initialVm)
            initialVm.AskToDefineProperties = AskToDefinePropertiesAsync;
        DataContextChanged += (_, _) =>
        {
            if (DataContext is SystemBrowserViewModel boundVm)
                boundVm.AskToDefineProperties = AskToDefinePropertiesAsync;
        };
        TalkDslIntelliSense.Attach(WorkspaceEditor, () => DataContext as SystemBrowserViewModel);
        SmalltalkEditor.TextArea.AddHandler(
            PointerPressedEvent,
            OnEditorGutterPressed,
            RoutingStrategies.Tunnel,
            handledEventsToo: true);

        SmalltalkEditor.TextChanged += (_, _) =>
        {
            if (DataContext is SystemBrowserViewModel vm)
                vm.EditorText = SmalltalkEditor.Text;
        };

        NewProtocolTextBox.KeyDown += (_, ke) =>
        {
            if (DataContext is not SystemBrowserViewModel vm) return;
            if (ke.Key == Key.Enter)
            {
                vm.ConfirmNewProtocol();
                ke.Handled = true;
            }
            else if (ke.Key == Key.Escape)
            {
                vm.CancelNewProtocol();
                ke.Handled = true;
            }
        };

        RunDesktopAppButton.Click += (_, _) =>
        {
            if (DataContext is SystemBrowserViewModel vm)
                LaunchLiveApp(vm);
        };
        ImportMauiButton.Click += async (_, _) => await ImportMauiProjectAsync();
        CreateProjectButton.Click += async (_, _) => await CreateProjectAsync();
        OpenProjectButton.Click += async (_, _) => await OpenProjectAsync();
        DebugItButton.Click += (_, _) =>
        {
            if (DataContext is SystemBrowserViewModel vm)
                RunWorkspaceSnippet(vm, stepInto: true);
        };
        ResumeDeviceButton.Click += async (_, _) => await ResumeDeviceAsync();
        RefreshMigrationGapsButton.Click += (_, _) =>
        {
            if (DataContext is SystemBrowserViewModel vm)
                vm.RefreshMigrationGapsFromUi();
        };
        RefreshHostParityGapsButton.Click += (_, _) =>
        {
            if (DataContext is SystemBrowserViewModel vm)
                vm.RefreshHostParityGapsFromUi();
        };
        StartInspectorServer();
        ClassesListBox.Tapped += (_, _) =>
        {
            if (DataContext is SystemBrowserViewModel vm && vm.SelectedClass is not null && vm.SelectedMethod is not null)
                vm.ShowClassDefinition();
        };

        InstallSelectorBrowseContextMenu();

        DataContextChanged += (_, _) => BindViewModel(DataContext as SystemBrowserViewModel);
    }

    private async Task<IReadOnlyList<(MissingWidgetProperty Missing, string? DefineOnClass)>?> AskToDefinePropertiesAsync(
        IReadOnlyList<MissingWidgetProperty> missing)
    {
        var dialog = new DefinePropertyWindow(missing);
        var choices = await dialog.ShowDialog<List<DefinePropertyChoice>?>(this);
        return choices?.Select(c => (c.Missing, c.DefineOnClass)).ToList();
    }

    private void InstallSelectorBrowseContextMenu()
    {
        var implementorsItem = new MenuItem { Header = "implementors" };
        var sendersItem = new MenuItem { Header = "senders" };
        var implementationItem = new MenuItem { Header = "implementation" };
        var propertyUsesItem = new MenuItem { Header = "property uses in hosts" };
        var browseClassItem = new MenuItem { Header = "browse class" };
        string? pendingSelector = null;
        string? pendingPrimitive = null;
        string? pendingProperty = null;
        string? pendingClass = null;

        // AvaloniaEdit keeps the caret on right-click; move it to the clicked word
        // (unless the click lands inside the current selection) so the menu acts on it.
        SmalltalkEditor.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(SmalltalkEditor).Properties.IsRightButtonPressed)
                return;
            var pos = SmalltalkEditor.GetPositionFromPoint(e.GetPosition(SmalltalkEditor));
            if (pos is null)
                return;
            var offset = SmalltalkEditor.Document.GetOffset(pos.Value.Location);
            var selStart = SmalltalkEditor.SelectionStart;
            var selEnd = selStart + SmalltalkEditor.SelectionLength;
            if (SmalltalkEditor.SelectionLength > 0 && offset >= selStart && offset <= selEnd)
                return;
            SmalltalkEditor.SelectionLength = 0;
            SmalltalkEditor.CaretOffset = offset;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        var menu = new ContextMenu();
        menu.Items.Add(browseClassItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(implementorsItem);
        menu.Items.Add(sendersItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(implementationItem);
        menu.Items.Add(propertyUsesItem);

        menu.Opening += (_, _) =>
        {
            pendingSelector = ResolveSelectorFromSmalltalkEditor();
            pendingPrimitive = ResolvePrimitiveFromSmalltalkEditor();
            pendingProperty = PrimitiveImplementationBrowser.ResolveWidgetPropertyName(
                SmalltalkEditor.Text ?? string.Empty, SmalltalkEditor.SelectedText, SmalltalkEditor.CaretOffset);
            propertyUsesItem.IsVisible = pendingProperty is not null;
            propertyUsesItem.Header = $"uses of property '{pendingProperty}' in hosts";
            pendingClass = ResolveClassFromSmalltalkEditor();
            browseClassItem.IsEnabled = pendingClass is not null;
            browseClassItem.Header = pendingClass is not null
                ? $"browse class {pendingClass}"
                : "browse class";
            var enabled = !string.IsNullOrEmpty(pendingSelector);
            implementorsItem.IsEnabled = enabled;
            sendersItem.IsEnabled = enabled;
            implementorsItem.Header = enabled
                ? $"implementors of #{pendingSelector}"
                : "implementors";
            sendersItem.Header = enabled
                ? $"senders of #{pendingSelector}"
                : "senders";

            var primitiveEnabled = !string.IsNullOrEmpty(pendingPrimitive);
            implementationItem.IsEnabled = primitiveEnabled;
            implementationItem.Header = primitiveEnabled
                ? $"implementation of #{pendingPrimitive}"
                : "implementation";
        };

        implementorsItem.Click += (_, _) =>
        {
            var selector = pendingSelector ?? ResolveSelectorFromSmalltalkEditor();
            if (!string.IsNullOrEmpty(selector))
                ShowSelectorBrowseResults(selector, senders: false);
        };
        sendersItem.Click += (_, _) =>
        {
            var selector = pendingSelector ?? ResolveSelectorFromSmalltalkEditor();
            if (!string.IsNullOrEmpty(selector))
                ShowSelectorBrowseResults(selector, senders: true);
        };
        implementationItem.Click += (_, _) =>
        {
            var primitive = pendingPrimitive ?? ResolvePrimitiveFromSmalltalkEditor();
            if (!string.IsNullOrEmpty(primitive))
                ShowPrimitiveImplementation(primitive);
        };
        propertyUsesItem.Click += (_, _) =>
        {
            if (pendingProperty is not null)
                ShowWidgetPropertyUsages(pendingProperty);
        };
        browseClassItem.Click += (_, _) =>
        {
            var className = pendingClass ?? ResolveClassFromSmalltalkEditor();
            if (className is not null && DataContext is SystemBrowserViewModel vm && !vm.NavigateToClass(className))
                vm.StatusMessage = $"browse class {className}: not found in the class list";
        };

        SmalltalkEditor.ContextMenu = menu;
    }

    private string? ResolveClassFromSmalltalkEditor()
    {
        var text = SmalltalkEditor.Text ?? string.Empty;
        return SelectorBrowser.ResolveClassName(
            (DataContext as SystemBrowserViewModel)?.Workspace,
            text,
            SmalltalkEditor.SelectedText,
            SmalltalkEditor.CaretOffset);
    }

    private string? ResolveSelectorFromSmalltalkEditor()
    {
        var text = SmalltalkEditor.Text ?? string.Empty;
        var selected = SmalltalkEditor.SelectedText;
        var caret = SmalltalkEditor.CaretOffset;
        return SelectorBrowser.ResolveSelector(text, selected, caret);
    }

    private string? ResolvePrimitiveFromSmalltalkEditor()
    {
        var text = SmalltalkEditor.Text ?? string.Empty;
        var selected = SmalltalkEditor.SelectedText;
        var caret = SmalltalkEditor.CaretOffset;
        return PrimitiveImplementationBrowser.ResolvePrimitiveName(text, selected, caret);
    }

    private void ShowPrimitiveImplementation(string primitiveName)
    {
        if (DataContext is not SystemBrowserViewModel vm)
            return;

        var repo = PrimitiveImplementationBrowser.TryFindRepoRoot(
            AppContext.BaseDirectory,
            vm.Workspace.ProjectRoot,
            Environment.CurrentDirectory);
        var report = PrimitiveImplementationBrowser.Find(repo, primitiveName);
        vm.StatusMessage = report.Sites.Count == 0
            ? $"implementation of #{report.PrimitiveName}: no host source matched"
            : $"implementation of #{report.PrimitiveName}: {report.Sites.Count} site{(report.Sites.Count == 1 ? "" : "s")}";

        var win = new PrimitiveImplementationWindow(report);
        win.Show(this);
    }

    private void ShowWidgetPropertyUsages(string propertyName)
    {
        if (DataContext is not SystemBrowserViewModel vm)
            return;

        var repo = PrimitiveImplementationBrowser.TryFindRepoRoot(
            AppContext.BaseDirectory,
            vm.Workspace.ProjectRoot,
            Environment.CurrentDirectory);
        var report = PrimitiveImplementationBrowser.FindWidgetPropertyUsages(repo, propertyName);
        var count = $"{report.Sites.Count} site{(report.Sites.Count == 1 ? "" : "s")}";
        vm.StatusMessage = $"uses of property '{report.PrimitiveName}': {count}";

        var declaredBy = report.CatalogMethods.Count == 0 ? "" : $" — declared by {string.Join(", ", report.CatalogMethods)}";
        var win = new PrimitiveImplementationWindow(
            report,
            title: $"uses of property '{report.PrimitiveName}' in hosts",
            subtitle: $"{count} reading \"{report.PrimitiveName}\"{declaredBy}");
        win.Show(this);
    }

    private void ShowSelectorBrowseResults(string selector, bool senders)
    {
        if (DataContext is not SystemBrowserViewModel vm)
            return;

        var methods = senders
            ? SelectorBrowser.FindSenders(vm.Workspace, selector)
            : SelectorBrowser.FindImplementors(vm.Workspace, selector);

        var kind = senders ? "Senders" : "Implementors";
        if (methods.Count == 0)
        {
            vm.StatusMessage = $"{kind} of #{selector}: none found";
            return;
        }

        vm.StatusMessage = $"{kind} of #{selector}: {methods.Count}";
        var win = new MessageBrowseWindow(
            title: $"{kind} of #{selector}",
            subtitle: $"{methods.Count} method{(methods.Count == 1 ? "" : "s")}",
            methods: methods,
            navigate: method =>
            {
                if (DataContext is SystemBrowserViewModel current)
                {
                    current.NavigateToMethod(method);
                    Activate();
                }
            });
        win.Show(this);
    }

    private Action<string>? _vmCopyHandler;
    private Action? _vmEditorBreakpointsHandler;
    private readonly BreakpointLineRenderer _breakpointRenderer = new();

    private void BindViewModel(SystemBrowserViewModel? vm)
    {
        if (_boundVm is not null)
        {
            if (_vmPropChangedHandler is not null)
                _boundVm.PropertyChanged -= _vmPropChangedHandler;
            if (_vmDebuggerActivatedHandler is not null)
                _boundVm.DebuggerActivated -= _vmDebuggerActivatedHandler;
            if (_vmCopyHandler is not null)
                _boundVm.CopyToClipboardRequested -= _vmCopyHandler;
            if (_vmEditorBreakpointsHandler is not null)
                _boundVm.EditorBreakpointsChanged -= _vmEditorBreakpointsHandler;
            _sourceWatcher?.Dispose();
            _sourceWatcher = null;
        }

        _boundVm = vm;
        if (vm is null) return;

        Title = $"TalkDSL Studio — {vm.Workspace.ProjectRoot}";
        StartSourceWatcher(vm);

        SmalltalkEditor.Text = vm.EditorText;
        WorkspaceEditor.Text = vm.WorkspacePlaygroundText;
        SwiftEditor.Text = vm.SwiftPreview;
        KotlinEditor.Text = vm.KotlinPreview;
        CSharpDesktopEditor.Text = vm.CsharpDesktopPreview;
        CSharpEditor.Text = vm.CsharpPreview;

        _vmPropChangedHandler = (_, e) =>
        {
            if (e.PropertyName == nameof(vm.EditorText) && SmalltalkEditor.Text != vm.EditorText)
            {
                SmalltalkEditor.Text = vm.EditorText;
                RefreshBreakpointMarkers();
            }
            else if (e.PropertyName == nameof(vm.SwiftPreview))
                SwiftEditor.Text = vm.SwiftPreview;
            else if (e.PropertyName == nameof(vm.KotlinPreview))
                KotlinEditor.Text = vm.KotlinPreview;
            else if (e.PropertyName == nameof(vm.CsharpDesktopPreview))
                CSharpDesktopEditor.Text = vm.CsharpDesktopPreview;
            else if (e.PropertyName == nameof(vm.CsharpPreview))
                CSharpEditor.Text = vm.CsharpPreview;
            else if (e.PropertyName == nameof(vm.IsAddingProtocol) && vm.IsAddingProtocol)
                Dispatcher.UIThread.Post(() => NewProtocolTextBox.Focus());
            else if (e.PropertyName == nameof(vm.IsCreatingNewItem) && vm.IsCreatingNewItem)
                Dispatcher.UIThread.Post(() => SmalltalkEditor.Focus());
        };
        vm.PropertyChanged += _vmPropChangedHandler;

        _vmEditorBreakpointsHandler = () =>
        {
            if (_isClosed) return;
            if (Dispatcher.UIThread.CheckAccess())
                RefreshBreakpointMarkers();
            else
                Dispatcher.UIThread.Post(RefreshBreakpointMarkers);
        };
        vm.EditorBreakpointsChanged += _vmEditorBreakpointsHandler;
        RefreshBreakpointMarkers();

        _vmDebuggerActivatedHandler = () =>
        {
            if (!_isClosed)
                Activate();
        };
        vm.DebuggerActivated += _vmDebuggerActivatedHandler;

        _vmCopyHandler = text =>
        {
            _ = Dispatcher.UIThread.InvokeAsync(async () =>
            {
                var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard is not null)
                    await clipboard.SetTextAsync(text);
            });
        };
        vm.CopyToClipboardRequested += _vmCopyHandler;

        // Opening a project path from the CLI should show the Live host immediately
        // (same as clicking Run Desktop App) so MAUI ↔ Live compare is one step.
        var initialPath = Program.InitialProjectPath;
        if (!_autoLiveLaunched
            && !string.IsNullOrWhiteSpace(initialPath)
            && string.Equals(
                Path.GetFullPath(initialPath),
                Path.GetFullPath(vm.Workspace.ProjectRoot),
                StringComparison.OrdinalIgnoreCase))
        {
            _autoLiveLaunched = true;
            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed || !ReferenceEquals(DataContext, vm))
                    return;
                if (_liveWindows.Count == 0)
                    LaunchLiveApp(vm);
            }, DispatcherPriority.Loaded);
        }
    }

    private void StartSourceWatcher(SystemBrowserViewModel vm)
    {
        if (!Directory.Exists(vm.Workspace.ProjectRoot))
            return;

        vm.Workspace.MethodsSaved += () =>
        {
            if (_isClosed)
                return;
            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed || !ReferenceEquals(DataContext, vm))
                    return;
                foreach (var win in _liveWindows.ToList())
                    win.RefreshAfterSourceReload();
            });
        };

        _sourceWatcher = new StSourceWatcher(vm.Workspace.ProjectRoot, () =>
        {
            if (_isClosed)
                return;
            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed || !ReferenceEquals(DataContext, vm))
                    return;
                if (vm.Workspace.TryReloadIfSourcesChanged())
                {
                    vm.ApplyExternalSourceReload();
                    foreach (var win in _liveWindows)
                        win.RefreshAfterSourceReload();
                }

                // Gap markdown is outside the .st stamp. Refresh must still see a new
                // MigrationGaps/*.md even when the Smalltalk image did not change.
                vm.LoadMigrationGaps();
            });
        });
    }

    private async Task ImportMauiProjectAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select .NET MAUI Project Folder to Migrate",
            AllowMultiple = false
        });

        var selected = folders.FirstOrDefault();
        var mauiPath = selected?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(mauiPath) || !Directory.Exists(mauiPath))
            return;

        if (DataContext is SystemBrowserViewModel currentVm)
            currentVm.StatusMessage = $"Migrating MAUI project from {mauiPath}...";

        var outDir = Path.Combine(
            Directory.GetParent(mauiPath)?.FullName ?? Directory.GetCurrentDirectory(),
            new DirectoryInfo(mauiPath).Name + "-TalkDSL");

        try
        {
            var result = await Task.Run(() => MauiMigrator.Migrate(mauiPath, outDir, buildNativeTargets: true));
            var newWorkspace = new SmalltalkWorkspace(result.OutputDirectory);
            var newVm = new SystemBrowserViewModel(newWorkspace)
            {
                TranscriptText = result.ReportMarkdown,
                StatusMessage =
                    $"Imported MAUI '{result.ProjectName}' -> {result.EntryClassName} " +
                    $"({result.WidgetsMapped} widgets, {result.CommandsMigrated} commands, {result.GapCount} gaps, {result.WarningCount} warnings). Report: {result.ReportPath}"
            };
            newVm.LoadMigrationGaps();
            DataContext = newVm;
            if (result.GapCount > 0)
                newVm.SelectedTabIndex = SystemBrowserViewModel.MigrationGapsTabIndex;
        }
        catch (Exception ex)
        {
            if (DataContext is SystemBrowserViewModel vm)
                vm.StatusMessage = $"MAUI migration failed: {ex.Message}";
        }
    }

    private async Task CreateProjectAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose an empty folder for the new TalkDSL project",
            AllowMultiple = false
        });

        var selected = folders.FirstOrDefault();
        var folder = selected?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return;

        if (Directory.EnumerateFiles(folder, "*.st", SearchOption.AllDirectories).Any())
        {
            if (DataContext is SystemBrowserViewModel busy)
                busy.StatusMessage = $"That folder already has Smalltalk files: {folder}";
            return;
        }

        var stem = ProjectStem(folder);
        var appClass = stem + "App";
        var projectClass = stem + "Project";
        Directory.CreateDirectory(Path.Combine(folder, "Projects"));
        Directory.CreateDirectory(Path.Combine(folder, "Shared"));
        File.WriteAllText(Path.Combine(folder, "Projects", "Projects.st"), ProjectSpecSource(projectClass, appClass, stem));
        File.WriteAllText(Path.Combine(folder, "Shared", stem + ".st"), AppSource(appClass));

        var workspace = new SmalltalkWorkspace(folder);
        var newVm = new SystemBrowserViewModel(workspace)
        {
            StatusMessage = $"Created {appClass} in {folder}. Run Desktop App starts it."
        };
        newVm.RefreshProjectsAndPackages(preferredClassName: appClass);
        DataContext = newVm;
    }

    private async Task OpenProjectAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Open a TalkDSL project folder",
            AllowMultiple = false
        });

        var selected = folders.FirstOrDefault();
        var folder = selected?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return;

        if (!Directory.EnumerateFiles(folder, "*.st", SearchOption.AllDirectories).Any())
        {
            if (DataContext is SystemBrowserViewModel empty)
                empty.StatusMessage = $"No Smalltalk (.st) files in {folder}";
            return;
        }

        try
        {
            var workspace = new SmalltalkWorkspace(folder);
            var newVm = new SystemBrowserViewModel(workspace)
            {
                StatusMessage = $"Opened {folder}"
            };
            DataContext = newVm;
        }
        catch (Exception ex)
        {
            if (DataContext is SystemBrowserViewModel vm)
                vm.StatusMessage = $"Could not open project: {ex.Message}";
        }
    }

    private static string ProjectStem(string folder)
    {
        var sb = new StringBuilder();
        foreach (var ch in new DirectoryInfo(folder).Name)
        {
            if (char.IsLetterOrDigit(ch))
                sb.Append(ch);
        }
        if (sb.Length == 0)
            return "Talk";
        if (!char.IsLetter(sb[0]))
            sb.Insert(0, 'A');
        if (char.IsLower(sb[0]))
            sb[0] = char.ToUpperInvariant(sb[0]);
        return sb.ToString();
    }

    private static string ProjectSpecSource(string projectClass, string appClass, string name) =>
        $$"""
        TalkDSLProject subclass: #{{projectClass}}
            instanceVariableNames: ''
            classVariableNames: ''.

        {{projectClass}} class >> spec [
            <protocol: 'project-spec'>
            ^ #{
                #name -> '{{name}}'.
                #entryClass -> #{{appClass}}.
                #packages -> #( 'App' ).
                #targets -> #( #swift #kotlin #csharpDesktop ).
                #excludeProtocols -> #( 'tests' 'dev-playground' 'project-spec' ).
                #interopLibraries -> #( ).
                #assets -> #( )
            }
        ]
        """;

    private static string AppSource(string appClass) =>
        $$"""
        SmalltalkMVUApp subclass: #{{appClass}}
            instanceVariableNames: ''
            classVariableNames: ''.

        {{appClass}} >> init [
            <protocol: 'mvu-lifecycle'>
            ^ #{ #count -> 0 }
        ]

        {{appClass}} >> update: msg model: model [
            <protocol: 'mvu-lifecycle'>
            (msg == #increment) ifTrue: [ ^ model at: #count putImmutable: ((model at: #count) + 1) ].
            ^ model
        ]

        {{appClass}} >> view: model dispatch: dispatch [
            <protocol: 'ui-views'>
            ^ VerticalStack new
                spacing: 12;
                padding: 24;
                add: (Label new text: (model at: #count) asString; yourself);
                add: (Button new text: '+'; onTap: [ dispatch value: #increment ]; yourself);
                yourself
        ]
        """;

    private void StartInspectorServer()
    {
        try
        {
            _inspectorListener = new HttpListener();
            _inspectorListener.Prefixes.Add("http://127.0.0.1:5199/inspector/");
            _inspectorListener.Start();
            _ = Task.Run(() => AcceptInspectorLoopAsync(_lifetimeCts.Token));
            InspectorStatusText.Text = "Inspector: :5199";
        }
        catch (Exception ex)
        {
            InspectorStatusText.Text = $"Inspector: {ex.Message}";
        }
    }

    private async Task AcceptInspectorLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _inspectorListener is { IsListening: true })
        {
            try
            {
                var ctx = await _inspectorListener.GetContextAsync();
                if (!ctx.Request.IsWebSocketRequest)
                {
                    ctx.Response.StatusCode = 400;
                    ctx.Response.Close();
                    continue;
                }

                var wsCtx = await ctx.AcceptWebSocketAsync(subProtocol: null);
                lock (_socketLock) _connectedDevices.Add(wsCtx.WebSocket);
                _ = Task.Run(() => ReceiveDeviceFramesAsync(wsCtx.WebSocket, ct));
            }
            catch when (ct.IsCancellationRequested)
            {
                break;
            }
            catch
            {
                if (ct.IsCancellationRequested) break;
            }
        }
    }

    private async Task ReceiveDeviceFramesAsync(WebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[4096];
        var sb = new StringBuilder();
        try
        {
            while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                sb.Clear();
                WebSocketReceiveResult result;
                do
                {
                    result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
                    if (result.MessageType == WebSocketMessageType.Close)
                        return;
                    sb.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                } while (!result.EndOfMessage);

                HandleInspectorPayload(sb.ToString());
            }
        }
        finally
        {
            lock (_socketLock) _connectedDevices.Remove(ws);
        }
    }

    private void HandleInspectorPayload(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var ev = root.TryGetProperty("event", out var evProp) ? evProp.GetString() : "";
            if (ev == "halt")
            {
                var loc = root.TryGetProperty("location", out var lProp) ? lProp.GetString() ?? "" : "";
                var file = root.TryGetProperty("file", out var fProp) ? fProp.GetString() ?? "" : "";
                var line = root.TryGetProperty("line", out var lineProp) && lineProp.TryGetInt32(out var ln) ? ln : 0;
                Dispatcher.UIThread.Post(() =>
                {
                    ResumeDeviceButton.IsEnabled = true;
                    InspectorStatusText.Text = $"HALTED: {loc} ({file}:{line})";
                    var parts = loc.Split(">>", StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 2 && DataContext is SystemBrowserViewModel vm)
                        vm.ShowHaltedMethod(parts[0], parts[1]);
                });
            }
            else if (ev == "mvu")
            {
                var app = root.TryGetProperty("app", out var aProp) ? aProp.GetString() ?? "" : "";
                var msg = root.TryGetProperty("msg", out var mProp) ? mProp.GetString() ?? "" : "";
                Dispatcher.UIThread.Post(() => InspectorStatusText.Text = $"[{app}] msg={msg}");
            }
            else if (ev == "hello")
            {
                Dispatcher.UIThread.Post(() => InspectorStatusText.Text = "Inspector: phone connected");
            }
            else if (ev == "dispatch")
            {
                var message = ReadDeviceDispatch(root);
                Dispatcher.UIThread.Post(() =>
                {
                    _liveWindows.FirstOrDefault()?.EnqueueExternalMessage(message);
                    InspectorStatusText.Text = "Inspector: device dispatch";
                });
            }
        }
        catch
        {
            // Ignore malformed inspector frames.
        }
    }

    private async Task ResumeDeviceAsync()
    {
        var payload = Encoding.UTF8.GetBytes("{\"command\":\"resume\"}");
        List<WebSocket> targets;
        lock (_socketLock) targets = _connectedDevices.Where(s => s.State == WebSocketState.Open).ToList();
        foreach (var ws in targets)
            await ws.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, CancellationToken.None);
        ResumeDeviceButton.IsEnabled = false;
        InspectorStatusText.Text = "Inspector: Resumed device";
    }

    /// <summary><c>toggleMenu</c> → symbol; <c>pushPage=#bookingView</c> → <c>#{ #type -&gt; #pushPage. #value -&gt; #bookingView }</c>.</summary>
    internal static object SnapshotMessage(string spec)
    {
        var eq = spec.IndexOf('=');
        if (eq < 0)
            return new StSymbol(spec);
        var raw = spec[(eq + 1)..];
        object? value = raw.StartsWith('#') ? new StSymbol(raw[1..])
            : long.TryParse(raw, out var n) ? n
            : raw;
        return new Dictionary<object, object?>
        {
            [new StSymbol("type")] = new StSymbol(spec[..eq]),
            [new StSymbol("value")] = value
        };
    }

    private static object ReadDeviceDispatch(JsonElement root)
    {
        if (root.TryGetProperty("type", out var typeProp))
        {
            var typeName = typeProp.GetString() ?? "";
            var value = "";
            if (root.TryGetProperty("value", out var valueProp))
                value = valueProp.ValueKind == JsonValueKind.String ? valueProp.GetString() ?? "" : valueProp.ToString();
            return new Dictionary<object, object?>
            {
                [new StSymbol("type")] = new StSymbol(typeName),
                [new StSymbol("value")] = value
            };
        }

        var name = root.TryGetProperty("msg", out var msgProp) ? msgProp.GetString() ?? "" : "";
        return new StSymbol(name);
    }

    private void PushSceneToDevices(string json)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        List<WebSocket> targets;
        lock (_socketLock)
            targets = _connectedDevices.Where(s => s.State == WebSocketState.Open).ToList();
        if (targets.Count == 0)
            return;

        _ = Task.Run(async () =>
        {
            foreach (var ws in targets)
            {
                try
                {
                    await ws.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, CancellationToken.None);
                }
                catch
                {
                    // The next render tries again. A dropped frame is not a failed save.
                }
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (!_isClosed)
                    InspectorStatusText.Text = $"Inspector: pushed scene to {targets.Count} device{(targets.Count == 1 ? "" : "s")}";
            });
        });
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs ke)
    {
        if (DataContext is not SystemBrowserViewModel vm) return;

        bool mod = ke.KeyModifiers.HasFlag(KeyModifiers.Control) || ke.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (mod && ke.Key == Key.S)
        {
            _ = vm.SaveMethod();
            ke.Handled = true;
        }
        else if (mod && ke.Key == Key.P)
        {
            RunWorkspaceSnippet(vm, stepInto: false);
            ke.Handled = true;
        }
        else if (mod && ke.Key == Key.D)
        {
            RunWorkspaceSnippet(vm, stepInto: true);
            ke.Handled = true;
        }
        // Prefer the interpreter pause flag — UI IsDebuggerPaused lags via Dispatcher.Post
        // and can miss the first step key or fire after the gate already resumed.
        else if (vm.Workspace.Interpreter.Debugger.IsPaused || vm.IsDebuggerPaused)
        {
            if (ke.Key == Key.F5) { vm.ContinueDebug(); ke.Handled = true; }
            else if (ke.Key == Key.F10) { vm.StepOverDebug(); ke.Handled = true; }
            else if (ke.Key == Key.F11 && ke.KeyModifiers.HasFlag(KeyModifiers.Shift)) { vm.StepOutDebug(); ke.Handled = true; }
            else if (ke.Key == Key.F11) { vm.StepIntoDebug(); ke.Handled = true; }
        }
    }

    private void RunWorkspaceSnippet(SystemBrowserViewModel vm, bool stepInto)
    {
        if (_isClosed) return;

        if (vm.Workspace.Interpreter.Debugger.IsPaused)
        {
            vm.StatusMessage = "Debugger is currently paused. Continue or Abort before starting another run.";
            vm.SelectedTabIndex = SystemBrowserViewModel.DebuggerTabIndex;
            return;
        }

        var selected = WorkspaceEditor.SelectedText;
        bool hasSelection = !string.IsNullOrWhiteSpace(selected);
        var code = hasSelection ? selected : WorkspaceEditor.Text;
        if (string.IsNullOrWhiteSpace(code))
        {
            vm.StatusMessage = "Workspace is empty.";
            return;
        }

        int insertOffset = hasSelection
            ? WorkspaceEditor.SelectionStart + WorkspaceEditor.SelectionLength
            : WorkspaceEditor.Text.Length;

        var dbg = vm.Workspace.Interpreter.Debugger;
        dbg.ResetStepState(force: true);
        if (stepInto)
        {
            dbg.ArmStepInto();
            vm.SelectedTabIndex = SystemBrowserViewModel.DebuggerTabIndex;
        }

        vm.StatusMessage = stepInto ? "Debugging Workspace snippet..." : "Evaluating Workspace snippet...";
        var token = _lifetimeCts.Token;

        _ = Task.Run(() =>
        {
            using (dbg.BindCancellation(token))
            {
                try
                {
                    var res = vm.Workspace.Interpreter.Evaluate(code);
                    var formatted = SmalltalkInterpreter.FormatValue(res);
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (_isClosed) return;
                        if (hasSelection && insertOffset <= WorkspaceEditor.Document.TextLength)
                            WorkspaceEditor.Document.Insert(insertOffset, $" \"=> {formatted}\"");
                        vm.DebuggerStatusText = $"Finished => {formatted}";
                        vm.StatusMessage = $"Evaluated => {formatted}";
                    });
                }
                catch (DebugAbortedException)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (_isClosed) return;
                        vm.DebuggerStatusText = "Aborted — idle.";
                        vm.StatusMessage = "Debug session aborted.";
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (_isClosed) return;
                        vm.DebuggerStatusText = $"Error: {ex.Message}";
                        vm.StatusMessage = $"Evaluation error: {ex.Message}";
                    });
                }
                finally
                {
                    dbg.ResetStepState(force: true);
                }
            }
        }, token);
    }

    private void LaunchLiveApp(SystemBrowserViewModel vm)
    {
        var projectEntryName = Environment.GetEnvironmentVariable("TALKDSL_LIVE_APP") is { Length: > 0 } liveAppOverride
            ? liveAppOverride
            : vm.Workspace.LastResolvedSpec?.Definition.EntryClass;

        // Prefer Projects.st #entryClass over the class list selection. Modal / login shells
        // define DetailPageApp / LoginPageApp first in Shared; selecting those must not Live
        // an empty page model instead of the shell.
        var appCls = (!string.IsNullOrWhiteSpace(projectEntryName)
                ? vm.Workspace.Classes.FirstOrDefault(c =>
                    c.Name == projectEntryName && IsMvuAppClass(vm, c))
                : null)
            ?? (IsMvuAppClass(vm, vm.SelectedClass) ? vm.SelectedClass : null)
            ?? vm.Workspace.Classes.FirstOrDefault(c => IsMvuAppClass(vm, c));

        if (appCls is null)
        {
            var requested = projectEntryName ?? vm.SelectedClass?.Name ?? "CounterApp";
            vm.StatusMessage = $"No SmalltalkMVUApp subclass found for '{requested}'.";
            return;
        }

        vm.StatusMessage = $"Launched live desktop app: {appCls.Name}";
        var win = new LiveDesktopAppWindow(vm.Workspace, appCls, () => vm.NotifyExecutionIdle())
        {
            ScenePushed = PushSceneToDevices,
            OpenMethod = (className, selector) =>
            {
                var method = ViewTreeParser.FindInstanceMethod(vm.Workspace, className, selector);
                if (method is null)
                    return;
                vm.NavigateToMethod(method);
                Activate();
            }
        };
        _liveWindows.Add(win);
        win.Closed += (_, _) => _liveWindows.Remove(win);
        win.Show();
    }

    private static bool IsMvuAppClass(SystemBrowserViewModel vm, St2Native.Core.Ast.ClassNode? cls)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = cls;
        while (current is not null && visited.Add(current.Name))
        {
            if (current.SuperclassName == "SmalltalkMVUApp")
                return true;
            if (string.IsNullOrEmpty(current.SuperclassName))
                return false;
            current = vm.Workspace.Classes.FirstOrDefault(c => c.Name == current.SuperclassName);
        }
        return false;
    }

    private void OnEditorGutterPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(SmalltalkEditor.TextArea).Properties.IsLeftButtonPressed)
            return;

        var onMargin = false;
        var source = e.Source as Visual;
        while (source is not null && !ReferenceEquals(source, SmalltalkEditor.TextArea))
        {
            if (source is AvaloniaEdit.Editing.LineNumberMargin)
                onMargin = true;
            source = source.GetVisualParent();
        }

        var areaPoint = e.GetPosition(SmalltalkEditor.TextArea);
        double marginWidth = 0;
        foreach (var margin in SmalltalkEditor.TextArea.LeftMargins)
            marginWidth += Math.Max(margin.Bounds.Width, margin.DesiredSize.Width);
        if (marginWidth < 8)
            marginWidth = 48;
        if (!onMargin && areaPoint.X > marginWidth + 4)
            return;

        var textPoint = e.GetPosition(SmalltalkEditor.TextArea.TextView);
        var pos = SmalltalkEditor.TextArea.TextView.GetPositionFloor(
            new Point(0, Math.Max(0, textPoint.Y)));
        if (pos is null || DataContext is not SystemBrowserViewModel vm)
            return;

        vm.ToggleLineBreakpoint(pos.Value.Location.Line);
        e.Handled = true;
    }

    private void OnFrameSourceLinePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control || control.DataContext is not DebugSourceLine line)
            return;
        if (!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
            return;
        if (DataContext is not SystemBrowserViewModel vm)
            return;

        vm.ToggleLineBreakpoint(line.ClassName, line.Selector, line.IsClassSide, line.MethodLine);
        e.Handled = true;
    }

    private void RefreshBreakpointMarkers()
    {
        if (DataContext is not SystemBrowserViewModel vm)
            return;
        _breakpointRenderer.SetLines(vm.BreakpointLinesForSelectedMethod());
        SmalltalkEditor.TextArea.TextView.InvalidateVisual();
    }
}

static class LiveEditMark
{
    public static readonly AttachedProperty<StWidgetNode?> NodeProperty =
        AvaloniaProperty.RegisterAttached<LiveDesktopAppWindow, Control, StWidgetNode?>("LiveEditNode");

    public static void SetNode(Control control, StWidgetNode node) => control.SetValue(NodeProperty, node);

    public static StWidgetNode? GetNode(Control control) => control.GetValue(NodeProperty);

    public static readonly AttachedProperty<IBrush?> TapIdleBrushProperty =
        AvaloniaProperty.RegisterAttached<LiveDesktopAppWindow, Control, IBrush?>("MvuTapIdleBrush");

    public static readonly AttachedProperty<IBrush?> TapHoverBrushProperty =
        AvaloniaProperty.RegisterAttached<LiveDesktopAppWindow, Control, IBrush?>("MvuTapHoverBrush");

    public static void SetTapBrushes(Control control, IBrush idle, IBrush hover)
    {
        control.SetValue(TapIdleBrushProperty, idle);
        control.SetValue(TapHoverBrushProperty, hover);
    }

    public static IBrush? GetTapIdleBrush(Control control) => control.GetValue(TapIdleBrushProperty);

    public static IBrush? GetTapHoverBrush(Control control) => control.GetValue(TapHoverBrushProperty);
}

public class LiveDesktopAppWindow : Window
{
    private readonly St2Native.Core.Workspace.SmalltalkWorkspace _workspace;
    private readonly St2Native.Core.Ast.ClassNode _appClass;
    private readonly Action? _onCycleFinished;
    private readonly StInstance _instance;
    private volatile object? _model;
    private readonly Border _host = new() { Padding = new Avalonia.Thickness(16) };
    private readonly TextBlock _stateBar = new() { FontSize = 12, Foreground = Brushes.LightGray };
    private readonly CheckBox _editUiToggle = new() { Content = "Edit UI" };
    private readonly TextBlock _editTarget = new()
    {
        Text = "Turn on to pick a widget or layout and edit its properties",
        VerticalAlignment = VerticalAlignment.Center,
        Foreground = new SolidColorBrush(Color.Parse("#6E6E73"))
    };
    private (string ClassName, string Selector, int Index)? _editSelection;
    /// <summary>Which on-screen copy of the selected source widget was clicked, in visual order.</summary>
    private int _editOccurrence;
    private bool _editCopyOnly;
    private StWidgetNode? _liveRootNode;
    private LivePropertySheetWindow? _propertySheet;
    private readonly List<Control> _editHighlighted = new();

    /// <summary>Opens a method in the class browser (class name, selector).</summary>
    public Action<string, string>? OpenMethod { get; set; }

    /// <summary>JSON scene frame for a connected phone. The browser sends it on the inspector socket.</summary>
    public Action<string>? ScenePushed { get; set; }

    public void EnqueueExternalMessage(object? msg) => EnqueueMvuWork(() => DispatchMessage(msg));

    private readonly CancellationTokenSource _lifetimeCts = new();
    private readonly StEffectRunner _effectRunner;
    private readonly Channel<Action> _mvuQueue = Channel.CreateUnbounded<Action>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });
    private volatile bool _isClosed;
    private Func<string?, CancellationToken, Task<(bool Ok, string Name, string Path, string? Error)>>? _folderPickHost;
    private LiveSpeechToTextHost? _speechHost;
    private Func<string, bool, Action<string>, CancellationToken, Task<string>>? _speechListenHost;
    private Action? _speechStopHost;
    private Action<string>? _speechPartialSink;
    private Func<string, string?, CancellationToken, Task>? _speakHost;
    private LiveCameraPreviewHost? _cameraHost;
    private Avalonia.Controls.Image? _cameraPreviewImage;
    private Bitmap? _cameraPreviewBitmap;
    private Border? _cameraPreviewChrome;
    private string _cameraStatusText = "";
    private int _pendingCount;
    /// <summary>Survives full-tree rebuilds so overlay light-dismiss stays armed while the pane stays open.</summary>
    private bool _flyoutDismissArmed;
    private bool _flyoutWasOpen;

    /// <summary>
    /// TalkDSL <c>userAppTheme:</c> — resolves AppThemeBinding without flipping Avalonia Fluent chrome
    /// (Live canvas stays Light per host-chrome rules).
    /// </summary>
    private bool _userAppThemeIsDark;
    /// <summary>Last <c>init</c> snapshot so a source reload can adopt edited defaults without wiping runtime state.</summary>
    private Dictionary<object, object?>? _initSnapshot;
    /// <summary>Reused SplitView so open/close can slide without rebuilding the page.</summary>
    private SplitView? _flyoutSplit;
    private StBlock? _flyoutOnDismiss;
    private bool _flyoutHandlersWired;
    private StWidgetNode? _flyoutPrevPane;
    private StWidgetNode? _flyoutPrevDetail;
    private StWidgetNode? _flyoutPendingPane;
    private StWidgetNode? _flyoutPendingDetail;
    /// <summary>True while applying model isOpen to IsPaneOpen so PaneClosing must not cancel or re-dispatch.</summary>
    private bool _flyoutApplyingModel;

    /// <summary>Prior TabBar selected index so HOST_PARITY TabBarSelectionSlide can animate across MVU rebuilds.</summary>
    private int _tabBarPrevSelectedIndex = -1;

    /// <summary>Widgets with animationKey: — Cmd animate: looks them up after each render.</summary>
    private readonly Dictionary<string, (Control Control, object? Spec)> _animationTargets =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Previous carousel Offset/Position so a rebuilt pager can animate a dot tap.</summary>
    private Vector? _carouselCarryOffset;
    private int _carouselCarryPosition = -1;

    /// <summary>
    /// True for one MVU cycle when the update returned <c>Cmd animate:</c> (InsertPageBefore /
    /// PopAsync). In-place widget diff would keep the previous page's buttons.
    /// </summary>
    private bool _rebuildTreeThisCycle;

    /// <summary>Local + remote bitmaps keyed by source string (asset name or URL).</summary>
    private static readonly ConcurrentDictionary<string, Bitmap?> ImageCache =
        new(StringComparer.OrdinalIgnoreCase);
    // Recipe sites (cookieandkate, wellplated, …) answer 403 to the default HttpClient
    // and 200 once the request looks like a browser. Without this, every remote Image stays a gray box.
    private static readonly HttpClient ImageHttp = CreateImageHttp();
    private static int _imageReloadQueued;

    /// <summary>
    /// DrawingView canvases survive MVU rebuilds (pointer capture / strokes must not reset mid-drag).
    /// Keyed by <c>drawingKey:</c> (default <c>drawing</c>).
    /// </summary>
    private readonly Dictionary<string, DrawingSurfaceState> _drawingSurfaces =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Sliders survive MVU rebuilds. While dragging, the same control stays in the tree
    /// so live tip-percent updates do not drop pointer capture. Keyed by <c>sliderKey:</c>.
    /// </summary>
    private readonly Dictionary<string, SliderSurface> _slidersByKey =
        new(StringComparer.OrdinalIgnoreCase);

    private sealed class SliderSurface
    {
        public required Slider Slider { get; init; }
        public bool Dragging;
        public double LastCommitted;
        public bool HandlersWired;
    }

    /// <summary>
    /// BugSweeper boards survive MVU rebuilds (tile state must not reset each timer tick).
    /// Keyed by <c>boardKey:</c> (default <c>board</c>).
    /// </summary>
    private readonly Dictionary<string, BugBoardSurface> _bugBoards =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Game of Life plates survive MVU rebuilds (alive cells + run timer must not reset each tick).
    /// Keyed by <c>boardKey:</c> (default <c>life</c>).
    /// </summary>
    private readonly Dictionary<string, LifeBoardSurface> _lifeBoards =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// MVU rebuilds replace the tree each keystroke. Remember which TextField had focus
    /// (and caret) so typing does not lose the insertion point.
    /// </summary>
    private readonly Dictionary<string, TextBox> _textFieldsByFocusKey =
        new(StringComparer.OrdinalIgnoreCase);
    private int _textFieldFocusSeq;
    private string? _retainTextFocusKey;
    /// <summary>SetFocusOnEntryCompleted: wins over capture during the Enter→next hop.</summary>
    private string? _forceFocusKey;
    private int _retainTextCaret;
    private int _retainTextSelStart;
    private int _retainTextSelEnd;
    /// <summary>
    /// Full MVU tree replace detaches focused TextBoxes and raises LostFocus. Skip onBlur:
    /// dispatch then (Property trigger / EnterExit fade) so rebuild does not clear focusedKey.
    /// </summary>
    private bool _suppressTextFieldBlurDispatch;
    private bool _resizeRenderPending;
    /// <summary>
    /// A render between press and release can replace the pressed Button, so the release
    /// never clicks (e.g. the TextBox blur fired by that press re-renders the page).
    /// </summary>
    private bool _pointerHeld;
    private const string TapTargetClass = "tdsl-tap";
    private Action? _rebuildAfterRelease;
    /// <summary>
    /// MVU rebuilds replace ScrollViewers; keep document-order offsets so animated taps
    /// do not jump the page back to the top. Cleared when #route / #sample changes.
    /// </summary>
    private readonly List<Vector> _retainScrollOffsets = new();
    private string? _scrollNavKey;
    private int _scrollRestoreIndex;
    private int _scrollRestoreGeneration;
    /// <summary>
    /// Previous view tree and the mounted root. Same idea as a Fabulous ViewNode:
    /// the next render diffs against these and keeps controls whose widget kind did not change.
    /// </summary>
    private StWidgetNode? _diffPrevRoot;
    private Control? _diffMounted;

    public LiveDesktopAppWindow(
        St2Native.Core.Workspace.SmalltalkWorkspace workspace,
        St2Native.Core.Ast.ClassNode appClass,
        Action? onCycleFinished = null)
    {
        _workspace = workspace;
        _appClass = appClass;
        _onCycleFinished = onCycleFinished;
        Title = $"Live TalkDSL App — {appClass.Name}";
        // Mac Catalyst samples open near 1024×768. Match that so a side-by-side Live window shows the same page.
        Width = 1024;
        Height = 900;
        // TALKDSL_LIVE_SIZE=412x915 opens Live at a phone size (phone idiom below 600 wide).
        if (Environment.GetEnvironmentVariable("TALKDSL_LIVE_SIZE") is { Length: > 0 } size &&
            size.Split('x', 'X') is [var sw, var sh] &&
            double.TryParse(sw, System.Globalization.CultureInfo.InvariantCulture, out var sizeW) &&
            double.TryParse(sh, System.Globalization.CultureInfo.InvariantCulture, out var sizeH))
        {
            Width = sizeW;
            Height = sizeH;
        }
        Opened += (_, _) =>
        {
            SyncScreenMetrics();
            EnqueueMvuWork(RenderCurrentModel);
            ScheduleSnapshotAndExit();
        };
        AddHandler(PointerPressedEvent, (_, e) => _pointerHeld = (e.Source as Visual)?.GetSelfAndVisualAncestors()
                .Any(v => v is Button || (v as Control)?.Classes.Contains(TapTargetClass) == true) == true,
            RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, (_, _) => ReleasePointerHold(), RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, (_, _) => ReleasePointerHold(), RoutingStrategies.Bubble, handledEventsToo: true);
        // MAUI OnSizeAllocated / AdaptiveTrigger re-evaluate on every resize: views that read
        // Screen width (Window width: N) must follow the window, not only the 800 crossing.
        // Coalesce the drag into one render per tick; the widget diff keeps the tree mounted.
        SizeChanged += (_, _) =>
        {
            var prevW = St2Native.Core.Interpreter.ScreenMetrics.Width;
            var prevH = St2Native.Core.Interpreter.ScreenMetrics.Height;
            var prevO = St2Native.Core.Interpreter.ScreenMetrics.Orientation;
            SyncScreenMetrics();
            RefreshResponsiveStacks();
            var changed = prevW != St2Native.Core.Interpreter.ScreenMetrics.Width
                          || prevH != St2Native.Core.Interpreter.ScreenMetrics.Height
                          || !string.Equals(prevO, St2Native.Core.Interpreter.ScreenMetrics.Orientation, StringComparison.OrdinalIgnoreCase);
            if (!changed || _resizeRenderPending)
                return;
            _resizeRenderPending = true;
            DispatcherTimer.RunOnce(() =>
            {
                _resizeRenderPending = false;
                if (!_isClosed)
                    EnqueueMvuWork(RenderCurrentModel);
            }, TimeSpan.FromMilliseconds(33));
        };

        _instance = _workspace.Interpreter.Instantiate(appClass.Name);
        _effectRunner = new StEffectRunner(
            _workspace.Interpreter,
            msg => EnqueueMvuWork(() => DispatchMessage(msg)),
            _lifetimeCts.Token);
        _effectRunner.StateChanged += RefreshStateBar;
        _effectRunner.AnimateKeyHandler = key =>
        {
            // Prefer sync play when already on the UI/MVU thread so we capture the
            // just-registered animationKey targets before any later rebuild.
            void Play()
            {
                if (_isClosed) return;
                if (_animationTargets.TryGetValue(key, out var entry))
                    _ = PlayWidgetAnimation(entry.Control, entry.Spec);
            }

            if (Dispatcher.UIThread.CheckAccess())
                Play();
            else
                Dispatcher.UIThread.Post(Play);
        };
        // Cmd swipe:to: — same Offset scrub as a finger swipe on the keyed carousel.
        _effectRunner.SwipeHandler = (key, position) =>
        {
            void Swipe()
            {
                if (_isClosed) return;
                ScrollViewer? sv = null;
                CarouselPagerState? state = null;
                if (_animationTargets.TryGetValue(key, out var entry) &&
                    entry.Control is ScrollViewer keyed &&
                    keyed.Tag is CarouselPagerState keyedState)
                {
                    sv = keyed;
                    state = keyedState;
                }
                else if (_host.GetVisualDescendants().OfType<ScrollViewer>()
                         .FirstOrDefault(s => s.Tag is CarouselPagerState) is { } found &&
                         found.Tag is CarouselPagerState foundState)
                {
                    sv = found;
                    state = foundState;
                }
                if (sv is null || state?.SnapTo is null) return;
                // TryPatch / rebuild carry may already be scrubbing to this page.
                if (state.AnimatingTo == position && state.SnapCts is not null)
                    return;
                if (state.HoldCarry is Vector carry)
                {
                    sv.Offset = carry;
                    state.HoldCarry = null;
                }
                FitCarouselPagesToViewport(sv, ResolveCarouselPages(state.Content));
                sv.UpdateLayout();
                state.SnapTo(position, true);
            }

            if (Dispatcher.UIThread.CheckAccess())
                Swipe();
            else
                Dispatcher.UIThread.Post(Swipe);
        };
        // CommunityToolkit FolderPicker → Avalonia StorageProvider (UI thread).
        _folderPickHost = PickFolderViaStorageProviderAsync;
        StTask.FolderPickAsyncHost = _folderPickHost;

        // CommunityToolkit SpeechToText → macOS SFSpeechRecognizer helper + partial MVU sink.
        _speechHost = new LiveSpeechToTextHost();
        _speechListenHost = _speechHost.ListenAsync;
        _speechStopHost = _speechHost.RequestStop;
        StTask.SpeechListenAsyncHost = _speechListenHost;
        StTask.SpeechStopHost = _speechStopHost;
        _speechPartialSink = text =>
        {
            EnqueueMvuWork(() =>
            {
                if (_isClosed) return;
                DispatchMessage(new Dictionary<object, object?>
                {
                    [new StSymbol("type")] = new StSymbol("sampleMsg"),
                    [new StSymbol("msg")] = new Dictionary<object, object?>
                    {
                        [new StSymbol("type")] = new StSymbol("speechPartial"),
                        [new StSymbol("text")] = text ?? ""
                    }
                });
            });
        };
        StTask.SpeechPartialSink = _speechPartialSink;
        _speakHost = SpeakViaPlatformAsync;
        StTask.SpeakAsyncHost = _speakHost;

        // Light content canvas so migrated MAUI Flyout pages match system ContentPage chrome.
        // App shell is Dark Fluent; without this, TextField :pointerover/:focus use near-black fills.
        RequestedThemeVariant = ThemeVariant.Light;
        Background = new SolidColorBrush(Color.Parse("#FFFFFF"));
        _host.Background = new SolidColorBrush(Color.Parse("#FFFFFF"));
        _host.Padding = new Avalonia.Thickness(0);
        _host.HorizontalAlignment = HorizontalAlignment.Stretch;
        _host.VerticalAlignment = VerticalAlignment.Stretch;
        _host.ClipToBounds = true;

        var editRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children =
            {
                _editUiToggle,
                _editTarget
            }
        };
        var editBar = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#F2F2F7")),
            BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
            BorderThickness = new Avalonia.Thickness(0, 0, 0, 1),
            Padding = new Avalonia.Thickness(10, 6),
            Child = editRow
        };
        _editUiToggle.IsCheckedChanged += (_, _) =>
        {
            if (_editUiToggle.IsChecked == true)
            {
                _editTarget.Text = "Click a widget to select it and edit its properties";
                return;
            }
            _propertySheet?.Close();
            ClearLiveSelection();
            _editTarget.Text = "Turn on to pick a widget or layout and edit its properties";
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && _editSelection is not null)
            {
                _propertySheet?.Close();
                ClearLiveSelection();
                e.Handled = true;
            }
        };
        _host.AddHandler(InputElement.PointerPressedEvent, OnLiveEditPointer, RoutingStrategies.Tunnel, handledEventsToo: true);

        var dock = new DockPanel();
        DockPanel.SetDock(editBar, Dock.Top);
        dock.Children.Add(editBar);
        // Dev state strip stays available for pause/errors but is hidden by default —
        // MAUI pages do not show a model dump under the content.
        var footer = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#F2F2F7")),
            BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
            BorderThickness = new Avalonia.Thickness(0, 1, 0, 0),
            Padding = new Avalonia.Thickness(10, 6),
            Child = _stateBar,
            IsVisible = false
        };
        _stateBar.Foreground = new SolidColorBrush(Color.Parse("#3A3A3C"));
        DockPanel.SetDock(footer, Dock.Bottom);
        dock.Children.Add(footer);
        dock.Children.Add(_host);
        Content = dock;

        void OnDebuggerPaused(DebugPauseSnapshot snapshot)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed) return;
                _stateBar.Text = $"⏸ PAUSED at {snapshot.LocationDisplay} — use Debugger tab in System Browser";
            });
        }

        _workspace.Interpreter.Debugger.Paused += OnDebuggerPaused;

        Closed += (_, _) =>
        {
            _isClosed = true;
            if (ReferenceEquals(StTask.FolderPickAsyncHost, _folderPickHost))
                StTask.FolderPickAsyncHost = null;
            _folderPickHost = null;
            if (ReferenceEquals(StTask.SpeechListenAsyncHost, _speechListenHost))
                StTask.SpeechListenAsyncHost = null;
            if (ReferenceEquals(StTask.SpeechStopHost, _speechStopHost))
                StTask.SpeechStopHost = null;
            if (ReferenceEquals(StTask.SpeechPartialSink, _speechPartialSink))
                StTask.SpeechPartialSink = null;
            if (ReferenceEquals(StTask.SpeakAsyncHost, _speakHost))
                StTask.SpeakAsyncHost = null;
            _speechListenHost = null;
            _speechStopHost = null;
            _speechPartialSink = null;
            try { _cameraHost?.Dispose(); } catch { /* ignore */ }
            _cameraHost = null;
            try { _cameraPreviewBitmap?.Dispose(); } catch { /* ignore */ }
            _cameraPreviewBitmap = null;
            _cameraPreviewImage = null;
            _cameraPreviewChrome = null;
            _bugBoards.Clear();
            _slidersByKey.Clear();
            _speakHost = null;
            _speechHost?.Dispose();
            _speechHost = null;
            _workspace.Interpreter.Debugger.Paused -= OnDebuggerPaused;
            _effectRunner.StateChanged -= RefreshStateBar;
            _effectRunner.Dispose();
            // Cancel before completing the queue: completing first can finish ProcessMvuQueueAsync,
            // which Disposes _lifetimeCts in its finally — then Cancel throws ObjectDisposedException.
            try { _lifetimeCts.Cancel(); }
            catch (ObjectDisposedException) { /* already torn down */ }
            _mvuQueue.Writer.TryComplete();
        };

        _ = Task.Run(() => ProcessMvuQueueAsync(_lifetimeCts.Token));

        EnqueueMvuWork(() =>
        {
            var (initialModel, initialCmd) = StTransition.Unwrap(_workspace.Interpreter.SendMessage(_instance, "init"));
            _model = initialModel;
            _initSnapshot = CloneModelDict(initialModel);
            ReconcileSubscriptions();
            // Force-clear leftover Debug It step mode before the first view paint.
            _workspace.Interpreter.Debugger.ResetStepState(force: true);
            RenderCurrentModel();
            _effectRunner.Execute(initialCmd);
        });
    }

    /// <summary>
    /// Re-run <c>view:dispatch:</c> and subscriptions against the current model after
    /// <c>.st</c> files were reloaded from disk. Preserves runtime edits, adopts
    /// <c>init</c> values that have not been changed in the running app, and backfills
    /// any new keys introduced by <c>init</c> (e.g. after remigration).
    /// </summary>
    public void RefreshAfterSourceReload()
    {
        if (_isClosed || _workspace.Interpreter.Debugger.IsPaused)
            return;
        EnqueueMvuWork(() =>
        {
            ApplyInitChangesFromReload();
            ReconcileSubscriptions();
            RenderCurrentModel();
        });
    }

    private void ApplyInitChangesFromReload()
    {
        try
        {
            var (freshModel, _) = StTransition.Unwrap(_workspace.Interpreter.SendMessage(_instance, "init"));
            if (freshModel is not Dictionary<object, object?> freshDict || freshDict.Count == 0)
                return;
            if (_model is not Dictionary<object, object?> currentDict)
            {
                _model = freshModel;
                _initSnapshot = CloneModelDict(freshModel);
                return;
            }

            var previousInit = _initSnapshot ?? currentDict;
            var merged = new Dictionary<object, object?>(currentDict);
            foreach (var kv in freshDict)
            {
                var keyName = kv.Key is StSymbol s ? s.Name : kv.Key?.ToString() ?? string.Empty;
                if (!TryGetModelValue(currentDict, keyName, out var currentValue))
                {
                    merged[kv.Key] = kv.Value;
                    continue;
                }

                // Keep taps / typing. If the running value is still the old init default,
                // take the edited default so #isDarkTheme -> true paints on save.
                if (TryGetModelValue(previousInit, keyName, out var previousDefault) &&
                    DiffValuesEqual(currentValue, previousDefault))
                    SetModelValue(merged, kv.Key, kv.Value);
            }

            _model = merged;
            _initSnapshot = CloneModelDict(freshDict);
        }
        catch
        {
            // Keep existing model if init throws mid-edit.
        }
    }

    private static Dictionary<object, object?>? CloneModelDict(object? model)
        => model is Dictionary<object, object?> dict ? new Dictionary<object, object?>(dict) : null;

    private static bool TryGetModelValue(Dictionary<object, object?> dict, string keyName, out object? value)
    {
        foreach (var kv in dict)
        {
            var name = kv.Key is StSymbol sym ? sym.Name : kv.Key?.ToString() ?? string.Empty;
            if (!string.Equals(name, keyName, StringComparison.Ordinal))
                continue;
            value = kv.Value;
            return true;
        }

        value = null;
        return false;
    }

    private static void SetModelValue(Dictionary<object, object?> dict, object key, object? value)
    {
        var keyName = key is StSymbol sym ? sym.Name : key?.ToString() ?? string.Empty;
        foreach (var existing in dict.Keys.ToList())
        {
            var name = existing is StSymbol existingSym ? existingSym.Name : existing?.ToString() ?? string.Empty;
            if (!string.Equals(name, keyName, StringComparison.Ordinal))
                continue;
            dict[existing] = value;
            return;
        }

        dict[key] = value;
    }

    private void EnqueueMvuWork(Action work)
    {
        if (_isClosed) return;

        int pending = Interlocked.Increment(ref _pendingCount);
        if (!_mvuQueue.Writer.TryWrite(work))
        {
            Interlocked.Decrement(ref _pendingCount);
            return;
        }

        if (pending > 1)
        {
            var queued = pending - 1;
            var modelSnapshot = SmalltalkInterpreter.FormatValue(_model);
            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed) return;
                _stateBar.Text = $"State: {modelSnapshot} ({queued} action{(queued == 1 ? "" : "s")} queued...)";
            });
        }
    }

    private async Task ProcessMvuQueueAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var work in _mvuQueue.Reader.ReadAllAsync(ct))
            {
                // Avalonia controls (Flyout/SplitView, brushes, Cursor, …) must mutate on the UI
                // thread. Running the whole MVU cycle there avoids "Call from invalid thread"
                // when onTap/onSelect blocks call dispatch → view rebuild.
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (ct.IsCancellationRequested || _isClosed)
                        return;

                    using (_workspace.Interpreter.Debugger.BindCancellation(ct))
                    {
                        try
                        {
                            work();
                        }
                        catch (DebugAbortedException)
                        {
                            if (_isClosed) return;
                            _stateBar.Text = "State: " + SmalltalkInterpreter.FormatValue(_model) + " (debug aborted)";
                        }
                        catch (Exception ex)
                        {
                            if (_isClosed) return;
                            _stateBar.Text = $"Runtime error: {ex.Message}";
                        }
                        finally
                        {
                            // Preserve an active Step Into/Over session across queued MVU work;
                            // only clears when idle (Continue) so the next message is not sticky-stepping.
                            _workspace.Interpreter.Debugger.ResetStepState();
                            Interlocked.Decrement(ref _pendingCount);
                            _onCycleFinished?.Invoke();
                        }
                    }
                });
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _lifetimeCts.Dispose();
        }
    }

    /// <summary><c>hotelSelected=@hotels.2</c> → the second row of <c>model at: #hotels</c> as the message value.</summary>
    private object ResolveSnapshotRow(object msg)
    {
        if (msg is not Dictionary<object, object?> dict ||
            dict.GetValueOrDefault(new StSymbol("value")) is not string spec ||
            !spec.StartsWith('@'))
            return msg;
        var parts = spec[1..].Split('.');
        if (_model is Dictionary<object, object?> model &&
            model.GetValueOrDefault(new StSymbol(parts[0])) is System.Collections.IEnumerable rows &&
            parts.Length == 2 && int.TryParse(parts[1], out var index))
            dict[new StSymbol("value")] = rows.Cast<object?>().ElementAtOrDefault(index - 1);
        return dict;
    }

    private void DispatchMessage(object? msg)
    {
        if (_isClosed) return;
        TryLaunchExternalUrl(msg);
        // MAUI Entry.Text is read at tap time. Live onChange can lag a keystroke
        // (IME / password / in-place TextField patch), so copy mounted editors
        // into the model when focusKey: matches a model key.
        AbsorbTextFieldsIntoModel(msg);
        var (nextModel, nextCmd) = StTransition.Unwrap(
            _workspace.Interpreter.SendMessage(_instance, "update:model:", msg, _model));
        _model = nextModel;
        ReconcileSubscriptions();
        // Do not force-clear here: Step Into/Over must survive update: → view: in the same cycle.
        _workspace.Interpreter.Debugger.ResetStepState();
        // NavStackChrome withCmd: (Cmd animate:) must not patch login onto main —
        // leftover Entry/Login onTap handlers bounce the user back to the login page.
        _rebuildTreeThisCycle = CommandContainsAnimate(nextCmd);
        try
        {
            RenderCurrentModel();
        }
        finally
        {
            _rebuildTreeThisCycle = false;
        }
        _effectRunner.Execute(nextCmd);
    }

    /// <summary>
    /// MAUI <c>Launcher.OpenAsync</c> for a dispatched <c>#{ #type -&gt; #openUrl. #value -&gt; url }</c>.
    /// Only http(s) URLs are opened.
    /// </summary>
    private static void TryLaunchExternalUrl(object? msg)
    {
        if (msg is not Dictionary<object, object?> dict)
            return;
        string? type = null;
        string? url = null;
        foreach (var kv in dict)
        {
            var key = kv.Key is StSymbol sym ? sym.Name : kv.Key?.ToString();
            var value = kv.Value is StSymbol vs ? vs.Name : kv.Value?.ToString();
            if (string.Equals(key, "type", StringComparison.Ordinal))
                type = value;
            else if (string.Equals(key, "value", StringComparison.Ordinal))
                url = value;
        }
        if (!string.Equals(type, "openUrl", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(url))
            return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri)
            {
                UseShellExecute = true
            });
        }
        catch
        {
            // Leave the recipe page up if the browser cannot be launched.
        }
    }

    /// <summary>
    /// Platform TTS for <c>TextToSpeech speak:</c> (macOS <c>say</c>).
    /// </summary>
    private static async Task SpeakViaPlatformAsync(string text, string? locale, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        if (OperatingSystem.IsMacOS())
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "/usr/bin/say",
                RedirectStandardInput = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add(text);
            if (!string.IsNullOrWhiteSpace(locale))
            {
                // Best-effort voice hint from culture prefix (en → Samantha often available).
                // Keep default voice when unknown.
            }

            using var process = System.Diagnostics.Process.Start(psi)
                ?? throw new StTaskException("Failed to start TextToSpeech (say).");
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            return;
        }

        throw new StTaskException("TextToSpeech is only available on macOS Live right now.");
    }

    /// <summary>
    /// Avalonia folder dialog for <c>FolderPicker pick</c> / <c>pickInitial:</c>.
    /// Must run on the UI thread; called from StTask background work via Dispatcher.
    /// </summary>
    private async Task<(bool Ok, string Name, string Path, string? Error)> PickFolderViaStorageProviderAsync(
        string? initialPathOrHint,
        CancellationToken ct)
    {
        if (_isClosed)
            return (false, "", "", "Live window closed");

        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            (bool Ok, string Name, string Path, string? Error) fail(string err) => (false, "", "", err);

            if (_isClosed)
                return fail("Live window closed");

            ct.ThrowIfCancellationRequested();

            IStorageFolder? start = null;
            var hint = (initialPathOrHint ?? "").Trim();
            string? startPath = null;
            if (hint.Equals("userProfile", StringComparison.OrdinalIgnoreCase) ||
                hint.Equals("~", StringComparison.OrdinalIgnoreCase))
            {
                startPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
            else if (hint.Equals("DCIM", StringComparison.OrdinalIgnoreCase))
            {
                var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                var dcim = Path.Combine(profile, "DCIM");
                startPath = Directory.Exists(dcim) ? dcim : profile;
            }
            else if (!string.IsNullOrWhiteSpace(hint) && Directory.Exists(hint))
            {
                startPath = hint;
            }

            if (!string.IsNullOrWhiteSpace(startPath))
            {
                try
                {
                    start = await StorageProvider.TryGetFolderFromPathAsync(startPath);
                }
                catch
                {
                    start = null;
                }
            }

            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Pick a folder",
                AllowMultiple = false,
                SuggestedStartLocation = start
            });

            ct.ThrowIfCancellationRequested();

            var selected = folders.FirstOrDefault();
            if (selected is null)
                return fail("Folder is not picked");

            var path = selected.TryGetLocalPath() ?? selected.Path?.LocalPath ?? selected.Name;
            var name = selected.Name;
            if (string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(path))
                name = System.IO.Path.GetFileName(path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));

            return (true, name ?? "", path ?? "", null);
        });
    }

    private void ReconcileSubscriptions()
    {
        if (_isClosed) return;
        var rawSub = _workspace.Interpreter.SendMessage(_instance, "subscriptions:", _model);
        _effectRunner.ReconcileSubscriptions(rawSub as StSub ?? StSub.None);
    }

    private string FormatStateBarText()
    {
        var baseText = "State: " + SmalltalkInterpreter.FormatValue(_model);
        var cmds = _effectRunner.ActiveCommandCount;
        var subs = _effectRunner.ActiveSubscriptionCount;
        if (cmds > 0 || subs > 0)
            return $"{baseText}  |  Tasks: {cmds}, Subs: {subs}";
        return baseText;
    }

    private void RefreshStateBar()
    {
        if (_isClosed || _workspace.Interpreter.Debugger.IsPaused) return;
        var text = FormatStateBarText();
        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosed || _workspace.Interpreter.Debugger.IsPaused) return;
            _stateBar.Text = text;
        });
    }

    /// <summary>
    /// <c>TALKDSL_LIVE_SNAPSHOT=/path.png</c>: save the first settled Live render and quit,
    /// so layout can be compared without screen-recording permission.
    /// </summary>
    private void ScheduleSnapshotAndExit()
    {
        var path = Environment.GetEnvironmentVariable("TALKDSL_LIVE_SNAPSHOT");
        if (string.IsNullOrWhiteSpace(path))
            return;
        // Comma-separated steps sent before the capture: symbol messages (e.g. toggleMenu),
        // tap@x;y (pointer click), type@x;y=text (set TextBox text), keys@x;y=text (click, then type per key).
        var steps = Environment.GetEnvironmentVariable("TALKDSL_LIVE_DISPATCH") is { Length: > 0 } messages
            ? messages.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [];
        DispatcherTimer.RunOnce(async () =>
        {
            try
            {
                foreach (var name in steps)
                    await RunSnapshotStepAsync(name);
                await Task.Delay(1500);
                var w = Math.Max(1, (int)Math.Ceiling(Bounds.Width));
                var h = Math.Max(1, (int)Math.Ceiling(Bounds.Height));
                using var bitmap = new RenderTargetBitmap(new PixelSize(w, h), new Vector(96, 96));
                bitmap.Render(this);
                bitmap.Save(path);
            }
            finally
            {
                Environment.Exit(0);
            }
        }, TimeSpan.FromSeconds(1.5));
    }

    private async Task RunSnapshotStepAsync(string name)
    {
        var at = name.IndexOf('@');
        if (at < 0 || name[..at] is not ("tap" or "type" or "keys"))
        {
            EnqueueMvuWork(() => DispatchMessage(ResolveSnapshotRow(MainWindow.SnapshotMessage(name))));
            await Task.Delay(300);
            return;
        }
        var kind = name[..at];
        var spec = name[(at + 1)..];
        var eq = spec.IndexOf('=');
        var text = eq >= 0 ? spec[(eq + 1)..] : null;
        var xy = (eq >= 0 ? spec[..eq] : spec).Split(';');
        var point = new Point(double.Parse(xy[0]), double.Parse(xy[1]));
        var chain = new List<Visual>();
        for (var v = this.InputHitTest(point) as Visual; v is not null; v = v.GetVisualParent())
            chain.Add(v);
        Console.Error.WriteLine($"[{name}] " + string.Join(" < ", chain.Take(6).Select(v => v.GetType().Name)));
        if (kind == "type" && chain.OfType<TextBox>().FirstOrDefault() is { } box)
        {
            box.Text = text;
            await Task.Delay(300);
            return;
        }
        if (chain.OfType<Control>().FirstOrDefault() is { } control)
        {
            var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            control.RaiseEvent(new PointerPressedEventArgs(control, pointer, this, point, 0,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.None));
            chain.OfType<InputElement>().FirstOrDefault(e => e.Focusable)?.Focus(NavigationMethod.Pointer);
            await Task.Delay(120);
            control.RaiseEvent(new PointerReleasedEventArgs(control, pointer, this, point, 0,
                new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None, MouseButton.Left));
        }
        await Task.Delay(300);
        if (kind != "keys" || text is null)
            return;
        foreach (var ch in text)
        {
            var focused = FocusManager?.GetFocusedElement() as InputElement;
            Console.Error.WriteLine($"[keys] '{ch}' focus={focused?.GetType().Name} text={(focused as TextBox)?.Text}");
            focused?.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = ch.ToString() });
            await Task.Delay(120);
        }
        var last = FocusManager?.GetFocusedElement();
        Console.Error.WriteLine($"[keys] done focus={last?.GetType().Name} text={(last as TextBox)?.Text}");
    }

    private void SyncScreenMetrics()
    {
        // HOST_PARITY: ScreenMetrics — Live Screen width/height/orientation follow the window.
        var w = (int)Math.Max(1, Bounds.Width > 1 ? Bounds.Width : Width);
        var h = (int)Math.Max(1, Bounds.Height > 1 ? Bounds.Height : Height);
        var orient = w >= h ? "landscape" : "portrait";
        try
        {
            var screen = Screens.ScreenFromVisual(this) ?? Screens.Primary;
            if (screen is not null)
            {
                var o = screen.CurrentOrientation;
                orient = o is ScreenOrientation.Landscape or ScreenOrientation.LandscapeFlipped
                    ? "landscape"
                    : "portrait";
            }
        }
        catch
        {
            // Fallback to window aspect when Screens is unavailable.
        }
        St2Native.Core.Interpreter.ScreenMetrics.Set(w, h, orient, "MacCatalyst");
    }

    private void ReleasePointerHold()
    {
        if (!_pointerHeld) return;
        _pointerHeld = false;
        if (_rebuildAfterRelease is null) return;
        // After the release has clicked; a newer render (the click's own) clears it first.
        Dispatcher.UIThread.Post(() => _rebuildAfterRelease?.Invoke(), DispatcherPriority.Background);
    }

    private void RenderCurrentModel()
    {
        SyncScreenMetrics();
        // Always serialize dispatch through the MVU queue (never call DispatchMessage
        // inline from a widget callback — that raced the UI thread with Flyout rebuilds).
        var dispatchBlock = new NativeDispatchBlock(
            _workspace.Interpreter,
            msg => EnqueueMvuWork(() => DispatchMessage(msg)));

        var rootWidget = _workspace.Interpreter.SendMessage(_instance, "view:dispatch:", _model, dispatchBlock);
        if (rootWidget is StWidgetNode styledRoot)
            _workspace.Interpreter.ApplyStyles(_instance, styledRoot);
        var stateText = FormatStateBarText();

        void Apply()
        {
            if (_isClosed) return;
            _rebuildAfterRelease = null;
            if (rootWidget is StWidgetNode renderedRoot)
                _liveRootNode = renderedRoot;
            // Open/close must not rebuild the page first. A full rebuild on the UI thread
            // stalls the slide, which is what makes the flyout feel like it jumps.
            if (rootWidget is StWidgetNode motionNode && TrySlideFlyout(motionNode))
            {
                _stateBar.Text = stateText;
                PublishScene(motionNode);
                return;
            }
            if (_pointerHeld)
            {
                _rebuildAfterRelease = Apply;
                return;
            }
            if (rootWidget is StWidgetNode w
                && !_rebuildTreeThisCycle
                && _diffMounted is not null
                && _diffPrevRoot is not null
                && ReferenceEquals(_host.Child, _diffMounted)
                && !string.Equals(w.Kind, "Flyout", StringComparison.Ordinal)
                && TryApplyWidgetDiff(_diffMounted, _diffPrevRoot, w))
            {
                _diffPrevRoot = w;
                _stateBar.Text = stateText;
                return;
            }

            CaptureFocusedTextField();
            CaptureScrollOffsets();
            _scrollRestoreIndex = 0;
            _scrollRestoreGeneration++;
            _textFieldsByFocusKey.Clear();
            _textFieldFocusSeq = 0;
            _userAppThemeIsDark = false;
            _diffPrevRoot = null;
            _diffMounted = null;
            _suppressTextFieldBlurDispatch = true;
            try
            {
                if (rootWidget is StWidgetNode built)
                {
                    // Keep the same SplitView instance across MVU renders so open/close animates.
                    if (string.Equals(built.Kind, "Flyout", StringComparison.Ordinal))
                    {
                        _host.Child = BuildOrUpdateFlyout(built);
                    }
                    else
                    {
                        _flyoutSplit = null;
                        _flyoutHandlersWired = false;
                        _flyoutOnDismiss = null;
                        _flyoutWasOpen = false;
                        _flyoutDismissArmed = false;
                        _flyoutPrevPane = null;
                        _flyoutPrevDetail = null;
                        _flyoutPendingPane = null;
                        _flyoutPendingDetail = null;
                        _animationTargets.Clear();
                        try
                        {
                            _host.Child = BuildControl(built);
                            _diffPrevRoot = built;
                            _diffMounted = _host.Child;
                        }
                        catch (Exception ex)
                        {
                            // Empty Live canvas with a healthy state bar usually means BuildControl
                            // threw before Child was assigned — surface it instead of a blank host.
                            _host.Child = new ScrollViewer
                            {
                                Content = new TextBlock
                                {
                                    Text = $"Live render error ({built.Kind}):\n{ex.GetType().Name}: {ex.Message}\n\n{ex.StackTrace}",
                                    TextWrapping = TextWrapping.Wrap,
                                    Margin = new Avalonia.Thickness(16),
                                    Foreground = new SolidColorBrush(Color.Parse("#B00020"))
                                }
                            };
                            _stateBar.Text = $"Runtime error: {ex.Message}";
                            return;
                        }
                    }
                }
                _stateBar.Text = stateText;
                if (rootWidget is StWidgetNode painted)
                    PublishScene(painted);
                RestoreFocusedTextField();
                // Re-assert after attach: first measure can clamp Offset to 0 (visible "shake").
                RestoreScrollOffsets(_scrollRestoreGeneration);
            }
            finally
            {
                _suppressTextFieldBlurDispatch = false;
            }
        }

        void ApplyAndReselect()
        {
            Apply();
            if (!_isClosed)
                RefreshLiveSelectionAfterRender();
        }

        if (Dispatcher.UIThread.CheckAccess())
            ApplyAndReselect();
        else
            Dispatcher.UIThread.Post(ApplyAndReselect);
    }

    /// <summary>
    /// Fabulous-style structural diff. Same widget kind and same props keep the Avalonia control.
    /// Children are reconciled in place, so a ScrollViewer stays mounted and the page does not shake.
    /// A changed leaf is replaced. A container whose own props changed is rebuilt.
    /// Returns false when this control cannot be updated and the caller must replace it.
    /// </summary>
    private bool TryApplyWidgetDiff(Control control, StWidgetNode prev, StWidgetNode next)
    {
        if (!string.Equals(prev.Kind, next.Kind, StringComparison.Ordinal))
            return false;
        LiveEditMark.SetNode(control, next);
        // Stack pages (login vs main) must not reconcile in place — leftover
        // Entry/onTap handlers bounce the user back to the previous screen.
        if (PageKeysDiffer(prev, next) || AnyDescendantPageKeysDiffer(prev, next))
            return false;
        if (WidgetTreeEquals(prev, next))
            return true;
        // TextField text:/onChange: change every keystroke. Replacing the TextBox
        // drops caret and focus. Patch the mounted editor instead.
        if (string.Equals(next.Kind, "TextField", StringComparison.Ordinal)
            && TryPatchTextFieldInPlace(control, next))
            return true;
        // AbsoluteLayout bounce: only layoutBounds: change each tick — reposition in place.
        if (string.Equals(next.Kind, "AbsoluteLayout", StringComparison.Ordinal)
            && control is Grid absHost
            && absHost.Tag is AbsoluteLayoutSurface absSurface
            && WidgetPropsEqual(prev, next)
            && prev.Children.Count == next.Children.Count
            && absSurface.Entries.Count == next.Children.Count)
        {
            for (var i = 0; i < next.Children.Count; i++)
                absSurface.Entries[i] = (absSurface.Entries[i].Control, next.Children[i]);
            LayoutAbsoluteLayoutSurface(absHost, absSurface);
            return true;
        }
        // Carousel Position ↔ IndicatorView: snap / rebind without rebuilding the ScrollViewer.
        if (string.Equals(next.Kind, "ScrollView", StringComparison.Ordinal)
            && control is ScrollViewer carouselSv
            && carouselSv.Tag is CarouselPagerState
            && TryPatchCarouselPagerInPlace(carouselSv, prev, next))
            return true;
        // Indicator dots: only backgroundColor: flips — patch fill in place (WireMvu chrome
        // otherwise keeps the first idle brush until a full replace).
        if ((string.Equals(next.Kind, "Card", StringComparison.Ordinal) ||
             string.Equals(next.Kind, "Border", StringComparison.Ordinal))
            && control is Border cardBorder
            && TryPatchCardBackgroundInPlace(cardBorder, prev, next))
            return true;
        // TabBar selectedItem: — rebind in place so the selection pill can slide (HOST_PARITY).
        if (string.Equals(next.Kind, "TabBar", StringComparison.Ordinal)
            && control is LiveTabBarControl liveTabBar
            && TryPatchTabBarInPlace(liveTabBar, next))
            return true;
        // Nested Flyout (Overlay root) must keep the same SplitView so a dot tap
        // can animate the existing carousel instead of rebuilding and hard-snapping.
        if (string.Equals(next.Kind, "Flyout", StringComparison.Ordinal)
            && control is SplitView
            && TryPatchFlyoutInPlace(control, prev, next))
            return true;
        if (!WidgetPropsEqual(prev, next))
            return false;
        if (prev.Children.Count != next.Children.Count && control is Grid)
            return false;

        if (control is ScrollViewer scroll && scroll.Content is Panel scrollBody
            && scrollBody.Children.Count == prev.Children.Count)
        {
            ReconcilePanelChildren(scrollBody, prev.Children, next.Children);
            return true;
        }

        if (control is StackPanel or WrapPanel or Grid
            && control is Panel panel
            && panel.Children.Count == prev.Children.Count
            && control.Tag is not AbsoluteLayoutSurface)
        {
            ReconcilePanelChildren(panel, prev.Children, next.Children);
            return true;
        }

        if (control is Decorator decorator && decorator.Child is Panel wrapped
            && wrapped.Children.Count == prev.Children.Count
            && decorator is not GridSpanSlot)
        {
            ReconcilePanelChildren(wrapped, prev.Children, next.Children);
            return true;
        }

        if (control is Decorator one && prev.Children.Count == 1 && one.Child is Control only)
        {
            if (TryApplyWidgetDiff(only, prev.Children[0], next.Children[0]))
                return true;
            var fresh = BuildControl(next.Children[0]);
            PreserveCellSlot(only, fresh);
            one.Child = fresh;
            return true;
        }

        return false;
    }

    /// <summary>MAUI AdaptiveTrigger MinWindowWidth: horizontal once Screen width reaches breakpoint:.</summary>
    private static Orientation ResponsiveStackOrientation(StWidgetNode node)
        => ResponsiveStackOrientation(GetDoubleProp(node, "breakpoint", 800));

    private static Orientation ResponsiveStackOrientation(double breakpoint)
        => ScreenMetrics.Width >= breakpoint ? Orientation.Horizontal : Orientation.Vertical;

    /// <summary>
    /// MAUI AdaptiveTrigger re-evaluates on Window.SizeChanged, independent of the view tree.
    /// The widget diff skips unchanged subtrees (a Card holding the stack), so flip every mounted
    /// ResponsiveStack straight from the window size instead of waiting for a node diff.
    /// HOST_PARITY: ResponsiveStackResizePatch
    /// </summary>
    private void RefreshResponsiveStacks()
    {
        _responsiveStacks.RemoveAll(entry => !entry.Panel.TryGetTarget(out _));
        foreach (var (weak, breakpoint) in _responsiveStacks)
        {
            if (weak.TryGetTarget(out var panel))
                panel.Orientation = ResponsiveStackOrientation(breakpoint);
        }
    }

    private readonly List<(WeakReference<StackPanel> Panel, double Breakpoint)> _responsiveStacks = new();

    private void ReconcilePanelChildren(Panel panel, List<StWidgetNode> prev, List<StWidgetNode> next)
    {
        var shared = Math.Min(prev.Count, next.Count);
        for (var i = 0; i < shared; i++)
        {
            var slot = panel.Children[i];
            if (slot is GridSpanSlot span && span.Child is Control spanned)
            {
                if (TryApplyWidgetDiff(spanned, prev[i], next[i]))
                    continue;
                var freshSpan = BuildControl(next[i]);
                PreserveCellSlot(spanned, freshSpan);
                span.Child = freshSpan;
                continue;
            }

            if (TryApplyWidgetDiff(slot, prev[i], next[i]))
                continue;
            var fresh = BuildControl(next[i]);
            // Same instance already in this slot (slider mid-drag). Leave it so pointer capture holds.
            if (ReferenceEquals(fresh, slot) &&
                i < panel.Children.Count &&
                ReferenceEquals(panel.Children[i], fresh))
                continue;
            PreserveCellSlot(slot, fresh);
            // A retained slider (or drawing surface) detaches itself inside BuildControl.
            // RemoveAt(i) would then delete the next sibling and the loop walks off the end.
            var stillThere = i < panel.Children.Count && ReferenceEquals(panel.Children[i], slot);
            if (stillThere)
                panel.Children.RemoveAt(i);
            if (!ReferenceEquals(fresh.Parent, panel))
                panel.Children.Insert(Math.Min(i, panel.Children.Count), fresh);
        }

        while (panel.Children.Count > next.Count)
            panel.Children.RemoveAt(panel.Children.Count - 1);
        for (var i = prev.Count; i < next.Count; i++)
            panel.Children.Add(BuildControl(next[i]));
    }

    private static void PreserveCellSlot(Control from, Control to)
    {
        to.HorizontalAlignment = from.HorizontalAlignment;
        to.VerticalAlignment = from.VerticalAlignment;
        Grid.SetRow(to, Grid.GetRow(from));
        Grid.SetColumn(to, Grid.GetColumn(from));
        Grid.SetRowSpan(to, Grid.GetRowSpan(from));
        Grid.SetColumnSpan(to, Grid.GetColumnSpan(from));
    }

    private static bool WidgetTreeEquals(StWidgetNode a, StWidgetNode b)
    {
        if (!string.Equals(a.Kind, b.Kind, StringComparison.Ordinal))
            return false;
        if (!WidgetPropsEqual(a, b))
            return false;
        if (a.Children.Count != b.Children.Count)
            return false;
        for (var i = 0; i < a.Children.Count; i++)
        {
            if (!WidgetTreeEquals(a.Children[i], b.Children[i]))
                return false;
        }
        return true;
    }

    private static bool PageKeysDiffer(StWidgetNode a, StWidgetNode b)
    {
        var left = PropAsString(GetProp(a, "pageKey"));
        var right = PropAsString(GetProp(b, "pageKey"));
        if (string.IsNullOrWhiteSpace(left) && string.IsNullOrWhiteSpace(right))
            return false;
        // One side stamped a page and the other did not — treat as a page change.
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
            return true;
        return !string.Equals(
            left.TrimStart('#'),
            right.TrimStart('#'),
            StringComparison.OrdinalIgnoreCase);
    }

    private static bool AnyDescendantPageKeysDiffer(StWidgetNode a, StWidgetNode b)
    {
        var n = Math.Min(a.Children.Count, b.Children.Count);
        for (var i = 0; i < n; i++)
        {
            if (PageKeysDiffer(a.Children[i], b.Children[i]))
                return true;
            if (AnyDescendantPageKeysDiffer(a.Children[i], b.Children[i]))
                return true;
        }
        return false;
    }

    private static bool CommandContainsAnimate(StCmd? cmd)
    {
        if (cmd is null || cmd.Kind == StCmdKind.None)
            return false;
        if (cmd.Kind == StCmdKind.Animate)
            return true;
        if (cmd.Kind == StCmdKind.Batch)
        {
            foreach (var child in cmd.Commands)
            {
                if (CommandContainsAnimate(child))
                    return true;
            }
        }
        return false;
    }

    private static bool WidgetPropsEqual(StWidgetNode a, StWidgetNode b)
    {
        if (a.Props.Count != b.Props.Count)
            return false;
        // ignoreBlockEnv: skip fresh dispatch/self each paint (#absTick) but still compare
        // route/item captures so catalog Cards rebuild when the openControl target changes.
        if (!DiffValuesEqual(a.OnDismiss, b.OnDismiss, ignoreBlockEnv: true))
            return false;
        foreach (var kv in a.Props)
        {
            if (!b.Props.TryGetValue(kv.Key, out var other)
                || !DiffValuesEqual(kv.Value, other, ignoreBlockEnv: true))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Compare block captures. When <paramref name="ignoreEphemeral"/>, skip dispatch/self/super
    /// (new each MVU paint) but still require route/item/etc. to match.
    /// </summary>
    private static bool BlockCapturedEnvsEqual(StBlock a, StBlock b, int depth, bool ignoreEphemeral)
    {
        static bool IsEphemeral(string key) =>
            key is "dispatch" or "self" or "super";

        if (!ignoreEphemeral)
        {
            if (a.CapturedEnv.Count != b.CapturedEnv.Count)
                return false;
            foreach (var kv in a.CapturedEnv)
            {
                if (!b.CapturedEnv.TryGetValue(kv.Key, out var other) ||
                    !DiffValuesEqual(kv.Value, other, depth + 1, ignoreBlockEnv: false))
                    return false;
            }
            return true;
        }

        foreach (var kv in a.CapturedEnv)
        {
            if (IsEphemeral(kv.Key))
                continue;
            if (!b.CapturedEnv.TryGetValue(kv.Key, out var other) ||
                !DiffValuesEqual(kv.Value, other, depth + 1, ignoreBlockEnv: true))
                return false;
        }

        foreach (var kv in b.CapturedEnv)
        {
            if (IsEphemeral(kv.Key))
                continue;
            if (!a.CapturedEnv.ContainsKey(kv.Key))
                return false;
        }

        return true;
    }

    private static bool DiffValuesEqual(object? a, object? b, int depth = 0, bool ignoreBlockEnv = false)
    {
        if (depth > 32)
            return false;
        if (ReferenceEquals(a, b))
            return true;
        if (a is null || b is null)
            return false;
        if (a is StSymbol sa && b is StSymbol sb)
            return string.Equals(sa.Name, sb.Name, StringComparison.Ordinal);
        if (a is StBlock ba && b is StBlock bb)
        {
            if (!string.Equals(ba.Body, bb.Body, StringComparison.Ordinal))
                return false;
            if (ba.Parameters.Count != bb.Parameters.Count)
                return false;
            for (var i = 0; i < ba.Parameters.Count; i++)
            {
                if (!string.Equals(ba.Parameters[i], bb.Parameters[i], StringComparison.Ordinal))
                    return false;
            }
            // ignoreBlockEnv skips MVU-ephemeral captures (fresh dispatch each paint) so
            // #absTick does not rebuild chrome. Still compare route/item/name — ControlGallery
            // catalog rows share one onTap body; ignoring all env left stale openControl routes
            // after filter/search reconcile (label said GraphicsView, tap opened ActivityIndicator).
            if (!BlockCapturedEnvsEqual(ba, bb, depth, ignoreBlockEnv))
                return false;
            return true;
        }
        if (IsDiffNumber(a) && IsDiffNumber(b))
            return Convert.ToDouble(a, System.Globalization.CultureInfo.InvariantCulture)
                .Equals(Convert.ToDouble(b, System.Globalization.CultureInfo.InvariantCulture));
        if (a is string astr && b is string bstr)
            return string.Equals(astr, bstr, StringComparison.Ordinal);
        if (a is System.Collections.IDictionary da && b is System.Collections.IDictionary db)
        {
            if (da.Count != db.Count)
                return false;
            foreach (System.Collections.DictionaryEntry entry in da)
            {
                if (!db.Contains(entry.Key) || !DiffValuesEqual(entry.Value, db[entry.Key], depth + 1, ignoreBlockEnv))
                    return false;
            }
            return true;
        }
        if (a is System.Collections.IEnumerable ea && b is System.Collections.IEnumerable eb)
        {
            var left = ea.Cast<object?>().ToList();
            var right = eb.Cast<object?>().ToList();
            if (left.Count != right.Count)
                return false;
            for (var i = 0; i < left.Count; i++)
            {
                if (!DiffValuesEqual(left[i], right[i], depth + 1, ignoreBlockEnv))
                    return false;
            }
            return true;
        }
        return Equals(a, b);
    }

    private static bool IsDiffNumber(object value)
        => value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal;

    /// <summary>
    /// Same duration / easing Fluent uses for <see cref="SplitView"/> pane open
    /// (HostParity FlyoutSlide: Live / Swift 0.32s / Kotlin tween(320)).
    /// NavigationPage push/pop reuses this chrome slide — do not invent a second curve.
    /// </summary>
    private static readonly TimeSpan HostChromeSlideDuration = TimeSpan.FromMilliseconds(320);

    private static readonly Easing HostChromeSlideEasing = new CubicEaseOut();

    /// <summary>
    /// IndicatorView → carousel page scroll: distance-scaled like a finger swipe
    /// (~1.2 px/ms, clamped). Same <see cref="HostChromeSlideEasing"/> as Flyout.
    /// </summary>
    private const double CarouselSwipePixelsPerMs = 1.2;
    private const int CarouselSwipeMinMs = 420;
    private const int CarouselSwipeMaxMs = 900;

    /// <summary>
    /// Slide the existing pane when the menu opens or closes. Rebuilding the page in that
    /// same turn is what made the flyout stutter.
    /// </summary>
    private bool TrySlideFlyout(StWidgetNode node)
    {
        var split = _flyoutSplit;
        if (split is null || _flyoutPrevPane is null || _flyoutPrevDetail is null)
            return false;
        if (!string.Equals(node.Kind, "Flyout", StringComparison.Ordinal))
            return false;

        var isOpen = GetProp(node, "isOpen") is true;
        var paneNode = node.Children.ElementAtOrDefault(0);
        var detailNode = node.Children.ElementAtOrDefault(1);
        if (paneNode is not { Kind.Length: > 0 } || detailNode is not { Kind.Length: > 0 })
            return false;

        _flyoutOnDismiss = GetProp(node, "onDismiss") as StBlock;
        var paneWidth = GetDoubleProp(node, "paneWidth", 250);
        split.OpenPaneLength = paneWidth;

        var same = FlyoutChromeEquals(_flyoutPrevPane, paneNode) && FlyoutChromeEquals(_flyoutPrevDetail, detailNode);
        var moving = isOpen != split.IsPaneOpen;
        if (!same && !moving)
            return false;

        if (!same)
        {
            _flyoutPendingPane = paneNode;
            _flyoutPendingDetail = detailNode;
        }

        ApplyFlyoutOpen(split, isOpen);
        NoteFlyoutOpen(isOpen);
        // PaneOpened/PaneClosed fire when IsPaneOpen changes, before the slide finishes.
        if (_flyoutPendingPane is not null || _flyoutPendingDetail is not null)
            ScheduleFlyoutFlush();
        return true;
    }

    private int _flyoutFlushGeneration;

    private void ScheduleFlyoutFlush()
    {
        var generation = ++_flyoutFlushGeneration;
        _ = WaitAndFlushFlyout(generation);
    }

    private async Task WaitAndFlushFlyout(int generation)
    {
        // Match HostChromeSlideDuration (Fluent pane slide); a hair under so content swaps as it settles.
        await Task.Delay((int)HostChromeSlideDuration.TotalMilliseconds - 20);
        if (generation != _flyoutFlushGeneration || _isClosed)
            return;
        await Dispatcher.UIThread.InvokeAsync(FlushFlyoutPending);
    }

    private void NoteFlyoutOpen(bool isOpen)
    {
        if (!isOpen)
            _flyoutWasOpen = false;
        else if (!_flyoutWasOpen)
            _flyoutDismissArmed = false;
        _flyoutWasOpen = isOpen;
    }

    /// <summary>
    /// Opens or closes the existing SplitView. Fluent animates the pane width.
    /// Do not set PART_PaneRoot Width or RenderTransform: a local width pins the
    /// menu open and the shade stays on the page.
    /// </summary>
    private void ApplyFlyoutOpen(SplitView split, bool open)
    {
        if (split.IsPaneOpen == open)
            return;
        _flyoutApplyingModel = true;
        try
        {
            split.IsPaneOpen = open;
        }
        finally
        {
            _flyoutApplyingModel = false;
        }
    }

    private void FlushFlyoutPending()
    {
        var split = _flyoutSplit;
        var pane = _flyoutPendingPane;
        var detail = _flyoutPendingDetail;
        _flyoutPendingPane = null;
        _flyoutPendingDetail = null;
        if (split is null || (pane is null && detail is null))
            return;

        _animationTargets.Clear();
        if (pane is { Kind.Length: > 0 })
        {
            split.Pane = BuildControl(pane);
            _flyoutPrevPane = pane;
        }

        if (detail is { Kind.Length: > 0 })
        {
            var built = BuildControl(detail);
            built.HorizontalAlignment = HorizontalAlignment.Stretch;
            built.VerticalAlignment = VerticalAlignment.Stretch;
            if (split.Content is Border host)
                host.Child = built;
            else
                split.Content = MakeFlyoutDetailHost(built);
            _flyoutPrevDetail = detail;
        }
    }

    private static Border MakeFlyoutDetailHost(Control? detail) => new()
    {
        Background = new SolidColorBrush(Color.Parse("#FFFFFF")),
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
        ClipToBounds = true,
        BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
        BorderThickness = new Avalonia.Thickness(0),
        Child = detail
    };

    private static bool FlyoutChromeEquals(StWidgetNode a, StWidgetNode b)
    {
        if (!string.Equals(a.Kind, b.Kind, StringComparison.Ordinal))
            return false;
        if (!FlyoutPropsEqual(a, b))
            return false;
        if (a.Children.Count != b.Children.Count)
            return false;
        for (var i = 0; i < a.Children.Count; i++)
        {
            if (!FlyoutChromeEquals(a.Children[i], b.Children[i]))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Patch a nested Flyout in place. Rebuilding the detail recreates the carousel,
    /// and WireCarouselPager then hard-snaps to the new page before Cmd swipe can animate.
    /// </summary>
    private bool TryPatchFlyoutInPlace(Control control, StWidgetNode prev, StWidgetNode next)
    {
        if (control is not SplitView split)
            return false;
        var panePrev = prev.Children.ElementAtOrDefault(0);
        var detailPrev = prev.Children.ElementAtOrDefault(1);
        var paneNext = next.Children.ElementAtOrDefault(0);
        var detailNext = next.Children.ElementAtOrDefault(1);
        if (panePrev is not { Kind.Length: > 0 } || detailPrev is not { Kind.Length: > 0 }
            || paneNext is not { Kind.Length: > 0 } || detailNext is not { Kind.Length: > 0 })
            return false;

        _flyoutOnDismiss = GetProp(next, "onDismiss") as StBlock;
        split.OpenPaneLength = GetDoubleProp(next, "paneWidth", 250);
        var isOpen = GetProp(next, "isOpen") is true;
        ApplyFlyoutOpen(split, isOpen);
        NoteFlyoutOpen(isOpen);
        if (!TryPatchFlyoutChildren(split, panePrev, paneNext, detailPrev, detailNext))
            return false;
        _flyoutPrevPane = paneNext;
        _flyoutPrevDetail = detailNext;
        return true;
    }

    private bool TryPatchFlyoutChildren(
        SplitView split,
        StWidgetNode panePrev,
        StWidgetNode paneNext,
        StWidgetNode detailPrev,
        StWidgetNode detailNext)
    {
        if (split.Pane is not Control pane)
            return false;
        if (!TryApplyWidgetDiff(pane, panePrev, paneNext))
            return false;
        Control? detail = split.Content is Border host ? host.Child : split.Content as Control;
        if (detail is null)
            return false;
        return TryApplyWidgetDiff(detail, detailPrev, detailNext);
    }

    private void CaptureCarouselCarry()
    {
        if (_host.Child is null) return;
        foreach (var sv in _host.GetVisualDescendants().OfType<ScrollViewer>())
        {
            if (sv.Tag is not CarouselPagerState state) continue;
            _carouselCarryOffset = sv.Offset;
            _carouselCarryPosition = state.ModelPosition;
            return;
        }
    }

    private static bool FlyoutPropsEqual(StWidgetNode a, StWidgetNode b)
    {
        if (a.Props.Count != b.Props.Count)
            return false;
        if (!DiffValuesEqual(a.OnDismiss, b.OnDismiss, ignoreBlockEnv: true))
            return false;
        foreach (var kv in a.Props)
        {
            if (!b.Props.TryGetValue(kv.Key, out var other) || !DiffValuesEqual(kv.Value, other, ignoreBlockEnv: true))
                return false;
        }
        return true;
    }

    private Control BuildOrUpdateFlyout(StWidgetNode node)
    {
        var paneWidth = GetDoubleProp(node, "paneWidth", 250);
        var isOpen = GetProp(node, "isOpen") is true;
        var paneNode = node.Children.ElementAtOrDefault(0);
        var detailNode = node.Children.ElementAtOrDefault(1);
        _flyoutOnDismiss = GetProp(node, "onDismiss") as StBlock;
        _flyoutPendingPane = null;
        _flyoutPendingDetail = null;

        var split = _flyoutSplit;
        var created = split is null;
        if (split is null)
        {
            split = new SplitView
            {
                OpenPaneLength = paneWidth,
                CompactPaneLength = 0,
                // Overlay-only so light-dismiss (click outside) works; Inline never closes on outside click.
                DisplayMode = SplitViewDisplayMode.Overlay,
                // Start closed so the first open can animate after attach.
                IsPaneOpen = false,
                UseLightDismissOverlayMode = true,
                // MAUI FlyoutPage chrome (white menu surface on Mac Catalyst).
                PaneBackground = new SolidColorBrush(Color.Parse("#FFFFFF")),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            _flyoutSplit = split;
        }

        split.OpenPaneLength = paneWidth;
        // Locked: Flyout must always overlay + shade the detail — never Inline (that pushes content).
        split.DisplayMode = SplitViewDisplayMode.Overlay;
        split.UseLightDismissOverlayMode = true;
        split.PaneBackground = new SolidColorBrush(Color.Parse("#FFFFFF"));
        // Keep the mounted pane/detail when only carouselPosition: / dot fills changed.
        if (!created
            && _flyoutPrevPane is not null
            && _flyoutPrevDetail is not null
            && paneNode is { Kind.Length: > 0 }
            && detailNode is { Kind.Length: > 0 }
            && TryPatchFlyoutChildren(split, _flyoutPrevPane, paneNode, _flyoutPrevDetail, detailNode))
        {
            ApplyFlyoutOpen(split, isOpen);
            NoteFlyoutOpen(isOpen);
            _flyoutPrevPane = paneNode;
            _flyoutPrevDetail = detailNode;
            return split;
        }

        CaptureCarouselCarry();
        // Drop stale animationKey registrations before rebuilding pane/detail (same as non-Flyout path).
        _animationTargets.Clear();
        split.Pane = paneNode is { Kind: not "" } ? BuildControl(paneNode) : null;
        // White detail surface fills the page like a MAUI ContentPage; receives light-dismiss hits.
        // ClipToBounds + Stretch so nested ScrollViewers get a finite viewport (otherwise they
        // size to content and never scroll — Gravatar Enable cache / Slider stay unreachable).
        var detail = detailNode is { Kind: not "" } ? BuildControl(detailNode) : null;
        if (detail is not null)
        {
            detail.HorizontalAlignment = HorizontalAlignment.Stretch;
            detail.VerticalAlignment = VerticalAlignment.Stretch;
        }
        split.Content = MakeFlyoutDetailHost(detail);
        if (paneNode is { Kind.Length: > 0 })
            _flyoutPrevPane = paneNode;
        if (detailNode is { Kind.Length: > 0 })
            _flyoutPrevDetail = detailNode;

        if (!_flyoutHandlersWired)
        {
            _flyoutHandlersWired = true;
            // Arm only after the opening click's pointer release has been processed; otherwise
            // Overlay light-dismiss on the detail "Open menu" button closes the pane immediately.
            split.PaneOpened += (_, _) =>
            {
                _flyoutDismissArmed = false;
                Dispatcher.UIThread.Post(() => _flyoutDismissArmed = true, DispatcherPriority.Input);
            };
            split.PaneClosed += (_, _) => _flyoutDismissArmed = false;
            split.PaneClosing += (_, e) =>
            {
                // Allow MVU-driven IsPaneOpen=false to proceed (otherwise the pane sticks open forever).
                if (_flyoutApplyingModel)
                    return;
                // Ignore the light-dismiss that rides the same gesture that opened the pane.
                if (!_flyoutDismissArmed)
                {
                    e.Cancel = true;
                    return;
                }
                // Keep the native pane open until MVU sets isOpen:false (animated close on next render).
                e.Cancel = true;
                if (_flyoutOnDismiss is StBlock dismissBlock)
                    EnqueueMvuWork(() => dismissBlock.Value());
            };
        }

        NoteFlyoutOpen(isOpen);

        if (created && isOpen)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed || !ReferenceEquals(_flyoutSplit, split)) return;
                ApplyFlyoutOpen(split, true);
            }, DispatcherPriority.Loaded);
        }
        else
        {
            ApplyFlyoutOpen(split, isOpen);
        }

        return split;
    }

    /// <summary>
    /// MAUI Grid with star rows/columns and pixel gaps. Child <c>row:</c>/<c>column:</c> are 0-based.
    /// Gaps are extra definitions, so a span of N content cells covers N cells plus the gaps between them.
    /// </summary>
    private Control BuildStarGrid(StWidgetNode node)
    {
        // HOST_PARITY: Grid2DTracksAndSpans
        // HOST_PARITY: GridStarRowInScroll — Avalonia Grid star rows wrap when the
        // host height is unbounded (ScrollViewer), so CollectionView item rows stay visible.
        var columnSpec = PropAsString(GetProp(node, "columnWidths"));
        var cols = Math.Max(1, (int)GetDoubleProp(node, "columns", 1));
        if (!string.IsNullOrWhiteSpace(columnSpec))
        {
            var declaredCols = columnSpec.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Length;
            if (declaredCols > cols) cols = declaredCols;
        }
        var rows = Math.Max(1, (int)GetDoubleProp(node, "rows", 1));
        var gap = GetDoubleProp(node, "spacing", 0);
        var colLengths = ParseGridTracks(columnSpec, cols);
        var rowLengths = ParseGridTracks(PropAsString(GetProp(node, "rowHeights")), rows);
        var grid = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        if (ParseCardBackgroundBrush(node) is { } grad)
            grid.Background = grad;
        for (var r = 0; r < rows; r++)
        {
            if (r > 0 && gap > 0)
                grid.RowDefinitions.Add(new RowDefinition(new GridLength(gap, GridUnitType.Pixel)));
            grid.RowDefinitions.Add(new RowDefinition(rowLengths[r]));
        }
        for (var c = 0; c < cols; c++)
        {
            if (c > 0 && gap > 0)
                grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(gap, GridUnitType.Pixel)));
            grid.ColumnDefinitions.Add(new ColumnDefinition(colLengths[c]));
        }

        foreach (var childNode in node.Children)
        {
            // {OnIdiom Phone=False} collapses the child. Leave it out so it does not take a column.
            if (TryGetVisibleProp(childNode, out var childVisible) && !childVisible)
                continue;
            var child = BuildControl(childNode);
            // A fixed width/height stays that size and centers in the cell (color swatch, icon button).
            // alignment: #start keeps a chip content-sized (hero ".NET MAUI FUNDAMENTALS").
            var hasAlign = GetProp(childNode, "alignment") is not null
                           || GetProp(childNode, "horizontalAlignment") is not null
                           || GetProp(childNode, "hAlign") is not null;
            var hasVAlign = GetProp(childNode, "verticalAlignment") is not null
                            || GetProp(childNode, "vAlign") is not null;
            child.HorizontalAlignment = hasAlign
                ? ResolveHorizontalAlignment(childNode, HorizontalAlignment.Stretch)
                : TryGetDoubleProp(childNode, "width", out _)
                    ? HorizontalAlignment.Center
                    : HorizontalAlignment.Stretch;
            child.VerticalAlignment = hasVAlign
                ? ResolveVerticalAlignment(childNode, VerticalAlignment.Stretch)
                : TryGetDoubleProp(childNode, "height", out _)
                    ? VerticalAlignment.Center
                    : VerticalAlignment.Stretch;
            var row = Math.Max(0, (int)GetDoubleProp(childNode, "row", 0));
            var col = Math.Max(0, (int)GetDoubleProp(childNode, "column", 0));
            var rowSpan = Math.Max(1, (int)GetDoubleProp(childNode, "rowSpan", 1));
            var colSpan = Math.Max(1, (int)GetDoubleProp(childNode, "columnSpan", 1));
            var step = gap > 0 ? 2 : 1;
            // HOST_PARITY: GridSpanAutoColumn
            // Row-span must not inflate an Auto row (RPN display vs the C key).
            // Auto columns still take the spanning child's width (icon tile, date).
            var placed = rowSpan > 1 ? new GridSpanSlot { Child = child } : child;
            Grid.SetRow(placed, row * step);
            Grid.SetColumn(placed, col * step);
            Grid.SetRowSpan(placed, gap > 0 ? rowSpan * 2 - 1 : rowSpan);
            Grid.SetColumnSpan(placed, gap > 0 ? colSpan * 2 - 1 : colSpan);
            grid.Children.Add(placed);
        }

        return grid;
    }

    /// <summary>
    /// Grid child that fills its spanned cells. Auto rows ignore the spanned height
    /// so a tall key does not stretch a neighboring Auto row. Auto columns still
    /// take the child's width (HOST_PARITY: GridSpanAutoColumn).
    /// </summary>
    private sealed class GridSpanSlot : Decorator
    {
        protected override Size MeasureOverride(Size available)
        {
            if (Child is null)
                return default;
            Child.Measure(available);
            return new Size(Child.DesiredSize.Width, 0);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Child?.Arrange(new Rect(finalSize));
            return finalSize;
        }
    }

    /// <summary>MAUI RowDefinition list: <c>auto</c>, <c>*</c>, or <c>2*</c>. Missing entries are <c>*</c>.</summary>
    private static GridLength[] ParseGridTracks(string? spec, int count)
    {
        var parts = (spec ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var lengths = new GridLength[count];
        for (var i = 0; i < count; i++)
        {
            var token = i < parts.Length ? parts[i] : "*";
            if (token.Equals("auto", StringComparison.OrdinalIgnoreCase))
                lengths[i] = GridLength.Auto;
            else if (token == "*")
                lengths[i] = GridLength.Star;
            else if (token.EndsWith('*') &&
                     double.TryParse(token[..^1], System.Globalization.NumberStyles.Float,
                         System.Globalization.CultureInfo.InvariantCulture, out var weight) &&
                     weight > 0)
                lengths[i] = new GridLength(weight, GridUnitType.Star);
            else if (double.TryParse(token, System.Globalization.NumberStyles.Float,
                         System.Globalization.CultureInfo.InvariantCulture, out var px) &&
                     px >= 0)
                lengths[i] = new GridLength(px, GridUnitType.Pixel);
            else
                lengths[i] = GridLength.Star;
        }
        return lengths;
    }

    private Control BuildControl(StWidgetNode node)
    {
        ApplyUserAppThemeFromNode(node);

        Control control;
        bool handlesOwnBoxStyles = false;
        // GraphicsView sizes its inner canvas; pinning Width/Height on the stretch host
        // left-packs the clock in DemoSurface Cards (Avalonia Border fill + fixed size).
        bool skipOuterSize = false;

        switch (node.Kind)
        {
            case "VerticalStack":
            {
                // equalChildren: true → MAUI Grid rows (Calculator * * *; Game of Life Auto,*,Auto,Auto).
                // rowWeight: 0 (or rowAuto:) → Auto; rowWeight: N>0 → N*; omitted → 1*.
                if (HasFlag(node, "equalChildren") || GetProp(node, "equalChildren") is true)
                {
                    var vGap = GetDoubleProp(node, "spacing", 8);
                    var eq = new Grid
                    {
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Stretch,
                        RowDefinitions = new RowDefinitions()
                    };
                    var rowIsAuto = new bool[node.Children.Count];
                    for (var i = 0; i < node.Children.Count; i++)
                    {
                        if (i > 0)
                            eq.RowDefinitions.Add(new RowDefinition(new GridLength(vGap, GridUnitType.Pixel)));
                        var childNode = node.Children[i];
                        var autoRow = HasFlag(childNode, "rowAuto") ||
                                      GetProp(childNode, "rowAuto") is true ||
                                      (TryGetDoubleProp(childNode, "rowWeight", out var rw) && rw <= 0);
                        rowIsAuto[i] = autoRow;
                        if (autoRow)
                            eq.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                        else
                        {
                            var weight = TryGetDoubleProp(childNode, "rowWeight", out var starW) && starW > 0
                                ? starW
                                : 1.0;
                            eq.RowDefinitions.Add(new RowDefinition(new GridLength(weight, GridUnitType.Star)));
                        }
                    }
                    var row = 0;
                    var childIdx = 0;
                    foreach (var c in node.Children)
                    {
                        var child = BuildControl(c);
                        if (GetProp(c, "alignment") is null)
                            child.HorizontalAlignment = HorizontalAlignment.Stretch;
                        // Auto rows size to content (MAUI Auto); star rows fill (MAUI *).
                        child.VerticalAlignment = rowIsAuto[childIdx]
                            ? VerticalAlignment.Top
                            : VerticalAlignment.Stretch;
                        Grid.SetRow(child, row);
                        eq.Children.Add(child);
                        row += 2;
                        childIdx++;
                    }
                    control = eq;
                    break;
                }
                var sp = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Spacing = GetDoubleProp(node, "spacing", 8)
                };
                ApplyStackAlignment(sp, node, isVertical: true);
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                control = MaybeWrapStackWithTouchChrome(node, sp, isVertical: true);
                if (!ReferenceEquals(control, sp))
                    handlesOwnBoxStyles = true;
                break;
            }
            case "HorizontalStack":
            {
                var sp = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = GetDoubleProp(node, "spacing", 8)
                };
                ApplyStackAlignment(sp, node, isVertical: false);
                foreach (var c in node.Children)
                {
                    var child = BuildControl(c);
                    var vRaw = PropAsString(GetProp(c, "verticalAlignment") ?? GetProp(c, "vAlign"));
                    if (!string.IsNullOrWhiteSpace(vRaw))
                    {
                        child.VerticalAlignment = vRaw.Trim().TrimStart('#').ToLowerInvariant() switch
                        {
                            "start" or "top" => VerticalAlignment.Top,
                            "end" or "bottom" => VerticalAlignment.Bottom,
                            "stretch" or "fill" => VerticalAlignment.Stretch,
                            _ => VerticalAlignment.Center
                        };
                    }
                    sp.Children.Add(child);
                }
                control = MaybeWrapStackWithTouchChrome(node, sp, isVertical: false);
                if (!ReferenceEquals(control, sp))
                    handlesOwnBoxStyles = true;
                break;
            }
            case "WrapStack":
            {
                // HOST_PARITY: WrapStackLayout
                // MAUI FlexLayout Wrap → Avalonia WrapPanel (Easing gallery cards, etc.).
                var gap = GetDoubleProp(node, "spacing", 8);
                var wrap = new WrapPanel
                {
                    Orientation = Orientation.Horizontal,
                    ItemSpacing = gap,
                    LineSpacing = gap
                };
                foreach (var c in node.Children)
                    wrap.Children.Add(BuildControl(c));
                control = wrap;
                break;
            }
            case "ResponsiveStack":
            {
                // HOST_PARITY: ResponsiveStackOrientation — MAUI AdaptiveTrigger MinWindowWidth 800.
                var sp = new StackPanel
                {
                    Orientation = ResponsiveStackOrientation(node),
                    Spacing = GetDoubleProp(node, "spacing", 8)
                };
                _responsiveStacks.Add((new WeakReference<StackPanel>(sp), GetDoubleProp(node, "breakpoint", 800)));
                // HOST_PARITY: ResponsiveStackVerticalFill — Label TextBlocks are HorizontalAlignment.Stretch.
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                control = sp;
                break;
            }
            case "Overlay":
            {
                // Sized Overlay = MAUI same-cell Grid (AvatarView badges).
                // Unsized Overlay = full-bleed z-stack (page + ModalLayer), OR BugSweeper
                // Board cell (garden bed + centered ribbons / Play again — must NOT stretch
                // alignment:#center layers into a full-bleed red banner).
                var hasSize = TryGetDoubleProp(node, "width", out var ow) |
                              TryGetDoubleProp(node, "height", out var oh);
                var grid = new Grid
                {
                    ClipToBounds = false,
                    HorizontalAlignment = hasSize
                        ? ResolveHorizontalAlignment(node, HorizontalAlignment.Center)
                        : HorizontalAlignment.Stretch,
                    VerticalAlignment = hasSize ? VerticalAlignment.Center : VerticalAlignment.Stretch
                };
                if (TryGetDoubleProp(node, "width", out ow)) grid.Width = ow;
                if (TryGetDoubleProp(node, "height", out oh)) grid.Height = oh;
                if (ParseBrush(GetProp(node, "backgroundColor")) is { } overlayBg)
                    grid.Background = overlayBg;
                foreach (var c in node.Children)
                {
                    var layer = BuildControl(c);
                    // ModalLayer owns sheet alignment via its own verticalAlignment:/horizontalAlignment:.
                    // Never shrink the layer to the sheet — that leaves a banded scrim (RESULT stays bright).
                    if (string.Equals(c.Kind, "ModalLayer", StringComparison.OrdinalIgnoreCase))
                    {
                        layer.HorizontalAlignment = HorizontalAlignment.Stretch;
                        layer.VerticalAlignment = VerticalAlignment.Stretch;
                    }
                    else
                    {
                        var alignRaw = PropAsString(GetProp(c, "alignment")) ?? "";
                        var valignRaw = PropAsString(GetProp(c, "verticalAlignment") ?? GetProp(c, "vAlign")) ?? "";
                        ApplyOverlayLayerAlignment(layer, c, hasSize, alignRaw, valignRaw);
                    }
                    Grid.SetRow(layer, 0);
                    Grid.SetColumn(layer, 0);
                    grid.Children.Add(layer);
                }
                control = grid;
                handlesOwnBoxStyles = true;
                break;
            }
            case "AbsoluteLayout":
            {
                // HOST_PARITY: AbsoluteLayout Canvas PositionProportional
                // MAUI AbsoluteLayout → fill host + Canvas.SetLeft/Top (ControlGallery bounce).
                // Grid host gets the star-row size; bare Canvas often stays 0×0 until too late.
                var host = new Grid
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    ClipToBounds = true,
                    MinHeight = TryGetDoubleProp(node, "minHeight", out var absMinH) ? absMinH : 220
                };
                if (TryGetDoubleProp(node, "height", out var absH))
                    host.Height = absH;
                if (TryGetDoubleProp(node, "width", out var absW))
                    host.Width = absW;
                var canvas = new Canvas
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    ClipToBounds = true
                };
                var surface = new AbsoluteLayoutSurface(canvas);
                foreach (var c in node.Children)
                {
                    var child = BuildControl(c);
                    // Content-sized so PositionProportional uses (host - child) like MAUI AutoSize.
                    child.HorizontalAlignment = HorizontalAlignment.Left;
                    child.VerticalAlignment = VerticalAlignment.Top;
                    canvas.Children.Add(child);
                    surface.Entries.Add((child, c));
                }
                host.Children.Add(canvas);
                host.Tag = surface;

                void LayoutAbsoluteChildren() => LayoutAbsoluteLayoutSurface(host, surface);

                host.SizeChanged += (_, _) => LayoutAbsoluteChildren();
                host.AttachedToVisualTree += (_, _) =>
                {
                    Dispatcher.UIThread.Post(LayoutAbsoluteChildren, DispatcherPriority.Loaded);
                    Dispatcher.UIThread.Post(LayoutAbsoluteChildren, DispatcherPriority.Render);
                };
                control = host;
                handlesOwnBoxStyles = true;
                break;
            }
            case "ModalLayer":
            {
                // Full-bleed scrim + centered (or aligned) sheet as siblings so light-dismiss
                // can fire on the scrim without swallowing sheet taps (MAUI Popup overlay).
                var scrimBrush = ParseBrush(GetProp(node, "backgroundColor"))
                    ?? new SolidColorBrush(Color.Parse("#66000000"));
                var root = new Grid
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    ClipToBounds = false
                };
                var dim = new Border
                {
                    Background = scrimBrush,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    IsHitTestVisible = true
                };
                root.Children.Add(dim);
                if (GetProp(node, "onDismiss") is StBlock dismissBlock)
                {
                    dim.PointerPressed += (_, e) =>
                    {
                        e.Handled = true;
                        EnqueueMvuWork(() => dismissBlock.Value());
                    };
                }
                if (node.Children.Count > 0)
                {
                    var sheetNode = node.Children[0];
                    var sheet = BuildControl(sheetNode);
                    var hRaw = PropAsString(GetProp(node, "horizontalAlignment")
                        ?? GetProp(node, "hAlign")
                        ?? GetProp(sheetNode, "alignment")) ?? "center";
                    var vRaw = PropAsString(GetProp(node, "verticalAlignment")
                        ?? GetProp(node, "vAlign")
                        ?? GetProp(sheetNode, "verticalAlignment")) ?? "center";
                    sheet.HorizontalAlignment = hRaw.ToLowerInvariant() switch
                    {
                        "start" or "leading" or "left" => HorizontalAlignment.Left,
                        "end" or "trailing" or "right" => HorizontalAlignment.Right,
                        "stretch" => HorizontalAlignment.Stretch,
                        _ => HorizontalAlignment.Center
                    };
                    sheet.VerticalAlignment = vRaw.ToLowerInvariant() switch
                    {
                        "start" or "top" => VerticalAlignment.Top,
                        "end" or "bottom" => VerticalAlignment.Bottom,
                        "stretch" => VerticalAlignment.Stretch,
                        _ => VerticalAlignment.Center
                    };
                    // Keep sheet above scrim; absorb presses so they do not hit the dim layer.
                    sheet.PointerPressed += (_, e) => e.Handled = true;
                    root.Children.Add(sheet);
                }
                control = root;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Card":
            {
                // Single child (e.g. DockPanel) must stretch into the card — a StackPanel
                // would only give it its desired size and break LastChildFill docking.
                Control cardContent;
                if (node.Children.Count == 1)
                {
                    var only = node.Children[0];
                    cardContent = BuildControl(only);
                    // Honor explicit alignment:/verticalAlignment: (MAUI Border HorizontalOptions /
                    // VerticalOptions). Width-only children pack start (progress fills). Otherwise
                    // stretch so DockPanel LastChildFill still works.
                    // GraphicsView clock: Stretch Grid fills the DemoSurface Card; Center canvas
                    // mid-card. Do not put Width/Height + Stretch on the clock itself (packs corner).
                    if (string.Equals(only.Kind, "GraphicsView", StringComparison.OrdinalIgnoreCase))
                    {
                        var clock = cardContent;
                        clock.HorizontalAlignment = HorizontalAlignment.Center;
                        clock.VerticalAlignment = VerticalAlignment.Center;
                        var host = new Grid
                        {
                            HorizontalAlignment = HorizontalAlignment.Stretch,
                            VerticalAlignment = VerticalAlignment.Stretch,
                            MinHeight = clock.Height > 0 ? clock.Height : 300
                        };
                        host.Children.Add(clock);
                        cardContent = host;
                    }
                    else
                    {
                        ApplyCardChildAlignment(only, cardContent);
                    }
                }
                else
                {
                    var sp = new StackPanel
                    {
                        Orientation = Orientation.Vertical,
                        Spacing = GetDoubleProp(node, "spacing", 8)
                    };
                    foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                    cardContent = sp;
                }
                // Prefer backgroundBrushStart/End (MAUI LinearGradientBrush on Border) over solid.
                var cardBg = ParseCardBackgroundBrush(node)
                    ?? new SolidColorBrush(Color.Parse("#FFFFFF"));
                var cardBorderBrush = GetProp(node, "borderColor") is null &&
                                      (GetProp(node, "borderThickness") is null)
                    ? new SolidColorBrush(Color.Parse("#C6C6C8"))
                    : ParseBrush(GetProp(node, "borderColor")) ?? Brushes.Transparent;
                var cardBorderThickness = TryGetDoubleProp(node, "borderThickness", out var bt)
                    ? bt
                    : (GetProp(node, "borderColor") is null ? 1 : 0);
                // Transparent / touch-target Cards skip the default hairline only when
                // borderColor: / borderThickness: were not declared (e.g. TouchBehavior).
                // A Transparent Popup still needs its white / LightGray frame.
                var borderDeclared =
                    GetProp(node, "borderColor") is not null || GetProp(node, "borderThickness") is not null;
                if (!borderDeclared && cardBg is SolidColorBrush scb && scb.Color.A < 8)
                {
                    cardBorderBrush = Brushes.Transparent;
                    cardBorderThickness = 0;
                }
                else if (!borderDeclared
                    && (GetProp(node, "onTap") is not null || GetProp(node, "onLongPress") is not null))
                {
                    // MAUI TouchBehavior layouts rarely show a ContentView hairline.
                    cardBorderBrush = Brushes.Transparent;
                    cardBorderThickness = 0;
                }

                // Sized avatar circles (MAUI Avatar 44×44) omit Padding — default 16 would
                // leave only a few pixels and clip "JD" to a single letter.
                var hasSizedBox = TryGetDoubleProp(node, "width", out _) &&
                                  TryGetDoubleProp(node, "height", out _);
                var cardPad = TryParseThickness(GetProp(node, "padding"), out var cardPadTh)
                    ? cardPadTh
                    : new Avalonia.Thickness(GetDoubleProp(node, "padding", hasSizedBox ? 0 : 16));
                var card = new Border
                {
                    // MAUI ContentView / frame: white surface, light hairline (unless touch chrome).
                    Background = cardBg,
                    Padding = cardPad,
                    CornerRadius = ParseCornerRadiusProp(GetProp(node, "cornerRadius"), 4),
                    BorderBrush = cardBorderBrush,
                    BorderThickness = new Avalonia.Thickness(cardBorderThickness),
                    HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Stretch),
                    VerticalAlignment = ResolveVerticalAlignment(node, VerticalAlignment.Stretch),
                    ClipToBounds = true,
                    Child = cardContent
                };
                if (TryBuildAvatarBoxShadow(node, out var cardShadow))
                {
                    card.BoxShadow = cardShadow;
                    card.ClipToBounds = false;
                }
                control = card;
                if (TryParseDashArray(GetProp(node, "strokeDashArray"), out var dashArray))
                {
                    var dashThickness = cardBorderThickness <= 0 ? 1.5 : cardBorderThickness;
                    card.BorderBrush = Brushes.Transparent;
                    card.BorderThickness = new Avalonia.Thickness(0);
                    var dashHost = new Grid
                    {
                        ClipToBounds = false,
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };
                    dashHost.Children.Add(card);
                    dashHost.Children.Add(BuildDashedStroke(
                        cardBorderBrush,
                        dashThickness,
                        ParseCornerRadiusProp(GetProp(node, "cornerRadius"), 4).TopLeft,
                        dashArray));
                    control = dashHost;
                }
                if (TryParseThickness(GetProp(node, "margin"), out var cardMargin))
                    card.Margin = cardMargin;
                var cardTap = GetProp(node, "onTap");
                var cardLongPress = GetProp(node, "onLongPress");
                // HOST_PARITY: CardAnimateOnTap — play animateOnTap: then onTap:.
                var cardAnim = GetProp(node, "animateOnTap");
                if (cardTap is not null || cardLongPress is not null || cardAnim is not null)
                {
                    card.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
                    var idle = card.Background ?? Brushes.White;
                    // Only use an alternate hover fill when hoveredBackgroundColor: is declared
                    // (MAUI TouchBehavior HoveredBackgroundColor) — never invent blue chrome.
                    var hover = ParseBrush(GetProp(node, "hoveredBackgroundColor")) ?? idle;
                    WireMvuSelectableChrome(
                        card,
                        idleBackground: idle,
                        hoverBackground: hover,
                        onTap: cardTap,
                        animateOnTap: cardAnim,
                        onLongPress: cardLongPress,
                        hoveredScale: GetDoubleProp(node, "hoveredScale", 1.0),
                        pressedBackground: ParseBrush(GetProp(node, "pressedBackgroundColor")),
                        pressedRotation: GetDoubleProp(node, "pressedRotation", 0),
                        pressAnimationMs: (int)GetDoubleProp(node, "pressAnimationMs", 250));
                }
                handlesOwnBoxStyles = true;
                break;
            }
            case "RefreshView":
            {
                // HOST_PARITY: RefreshViewPointerPull — MAUI RefreshView pull-to-refresh.
                control = BuildRefreshView(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "SwipeView":
            {
                // HOST_PARITY: SwipeViewReveal — swipe left to reveal rightItems:; Delete is not always visible.
                control = BuildSwipeView(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "ScrollView":
            {
                // HOST_PARITY: CarouselIndicatorPosition — horizontal carouselPosition:/onCarouselPosition:
                var orient = GetProp(node, "orientation")?.ToString()?.TrimStart('#') ?? "";
                var isBoth = string.Equals(orient, "both", StringComparison.OrdinalIgnoreCase);
                var isHoriz = isBoth ||
                              string.Equals(orient, "horizontal", StringComparison.OrdinalIgnoreCase);
                // MAUI Orientation=Both (FlexLayout monkey cards): horizontal row that can
                // also scroll vertically when the Live window is shorter than the cards.
                var sp = new StackPanel
                {
                    Orientation = isHoriz ? Orientation.Horizontal : Orientation.Vertical,
                    Spacing = GetDoubleProp(node, "spacing", 8)
                };
                foreach (var c in node.Children) sp.Children.Add(BuildControl(c));
                var scrollBg = ParseBrush(GetProp(node, "backgroundColor"));
                if (scrollBg is not null)
                    sp.Background = scrollBg;
                var pagerCandidate = isHoriz &&
                    (TryGetDoubleProp(node, "carouselPosition", out _) ||
                     GetProp(node, "onCarouselPosition") is StBlock);
                // Pager pages fill the carousel window. Peek padding would leave the
                // snapped picture inset from the left edge.
                if (!pagerCandidate && TryParseThickness(GetProp(node, "padding"), out var scrollPad))
                    sp.Margin = scrollPad; // content inset; ScrollViewer itself has no Padding
                var scrollView = new ScrollViewer
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    Background = scrollBg ?? Brushes.Transparent,
                    HorizontalScrollBarVisibility = ResolveScrollBarVisibility(
                        GetProp(node, "horizontalScrollBarVisibility"),
                        isHoriz
                            ? Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
                            : Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled),
                    // Always show a vertical bar when content can overflow (SampleMAUI Gravatar
                    // Enable cache / Slider sit below the fold in the Live window).
                    // Both keeps vertical Auto so 530px FlexLayout cards remain reachable.
                    VerticalScrollBarVisibility = ResolveScrollBarVisibility(
                        GetProp(node, "verticalScrollBarVisibility"),
                        isHoriz && !isBoth
                            ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
                            : Avalonia.Controls.Primitives.ScrollBarVisibility.Visible),
                    Content = sp
                };
                // Carousel Position owns the offset; retaining the pre-rebuild scroll fights SnapTo
                // (dot tap briefly restores the old page, then onCarouselPosition can revert the model).
                var useCarouselPager = pagerCandidate;
                TryGetDoubleProp(node, "carouselPosition", out var carouselPos);
                if (!useCarouselPager)
                    ApplyRetainedScrollOffset(scrollView);
                if (useCarouselPager)
                {
                    var pos = TryGetDoubleProp(node, "carouselPosition", out carouselPos)
                        ? (int)Math.Round(carouselPos)
                        : 0;
                    var dotCount = TryGetDoubleProp(node, "carouselDotCount", out var dotsRaw)
                        ? Math.Max(0, (int)Math.Round(dotsRaw))
                        : 0;
                    WireCarouselPager(
                        scrollView, sp, pos, dotCount,
                        GetProp(node, "onCarouselPosition") as StBlock);
                }
                control = scrollView;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Flyout":
                control = BuildOrUpdateFlyout(node);
                handlesOwnBoxStyles = true;
                break;
            case "Label":
            {
                var wrapText = LabelWraps(node);
                var tb = new TextBlock
                {
                    Text = GetProp(node, "text")?.ToString() ?? "",
                    FontSize = GetDoubleProp(node, "fontSize", 16),
                    FontWeight = HasFlag(node, "bold") ? FontWeight.Bold : FontWeight.Normal,
                    FontStyle = HasFlag(node, "italic") ? FontStyle.Italic : FontStyle.Normal,
                    // MAUI Rule / NoWrap long dashes must not explode desired width under
                    // unbounded StackPanel measure — clip + stretch like MaxLines=1.
                    TextWrapping = wrapText ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    TextTrimming = wrapText ? TextTrimming.None : TextTrimming.CharacterEllipsis,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    // MAUI / iOS primary label color when unspecified.
                    Foreground = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"))
                        ?? new SolidColorBrush(Color.Parse("#1C1C1E"))
                };
                if (ResolveWorkspaceFontWithTraits(GetProp(node, "fontFamily") ?? GetProp(node, "font")) is { } labelFont)
                {
                    tb.FontFamily = labelFont.Family;
                    if (!HasFlag(node, "bold") && labelFont.Weight != FontWeight.Normal)
                        tb.FontWeight = labelFont.Weight;
                    if (!HasFlag(node, "italic") && labelFont.Style != FontStyle.Normal)
                        tb.FontStyle = labelFont.Style;
                }
                // MAUI CharacterSpacing is in 1/100 em.
                if (TryGetDoubleProp(node, "characterSpacing", out var labelTracking))
                    tb.LetterSpacing = tb.FontSize * labelTracking / 100.0;
                // HOST_PARITY: LabelUnderline
                if (HasFlag(node, "underline"))
                    tb.TextDecorations = TextDecorations.Underline;
                // HOST_PARITY: LabelMaxWidth
                if (TryGetDoubleProp(node, "maxWidth", out var labelMaxW) && labelMaxW > 0)
                    tb.MaxWidth = labelMaxW;
                var alignRaw = GetProp(node, "alignment") is StSymbol asym
                    ? asym.Name
                    : GetProp(node, "alignment")?.ToString()?.TrimStart('#');
                // Side-docked Labels must size to text. A Stretch Grid DesiredWidth is 0 under
                // infinite Dock measure, which hid "Current page" / stack-row captions.
                var dockRawForLabel = GetProp(node, "dock");
                var dockNameForLabel = dockRawForLabel is StSymbol dsym
                    ? dsym.Name
                    : dockRawForLabel?.ToString()?.TrimStart('#');
                var sideDockedLabel = !string.IsNullOrWhiteSpace(dockNameForLabel) &&
                    (dockNameForLabel.Equals("left", StringComparison.OrdinalIgnoreCase) ||
                     dockNameForLabel.Equals("right", StringComparison.OrdinalIgnoreCase));
                var centerAlign = false;
                if (!string.IsNullOrWhiteSpace(alignRaw))
                {
                    switch (alignRaw.ToLowerInvariant())
                    {
                        case "center":
                            // MAUI Label HorizontalTextAlignment=Center + VerticalOptions=Center:
                            // wrap in a Grid so parent Stretch (Card) still fills while text stays
                            // centered on both axes (TextBlock alone tops itself when stretched).
                            tb.TextAlignment = TextAlignment.Center;
                            tb.VerticalAlignment = VerticalAlignment.Center;
                            if (sideDockedLabel)
                            {
                                tb.HorizontalAlignment = HorizontalAlignment.Center;
                            }
                            else
                            {
                                tb.HorizontalAlignment = HorizontalAlignment.Stretch;
                                centerAlign = true;
                            }
                            break;
                        case "end":
                        case "right":
                        case "trailing":
                            tb.TextAlignment = TextAlignment.Right;
                            tb.HorizontalAlignment = HorizontalAlignment.Stretch;
                            break;
                        case "start":
                        case "left":
                        case "leading":
                            tb.TextAlignment = TextAlignment.Left;
                            break;
                    }
                }
                Control labelBody = centerAlign
                    ? new Grid { Children = { tb } }
                    : tb;
                var labelTap = GetProp(node, "onTap");
                var labelAnim = GetProp(node, "animateOnTap");
                if (labelAnim is not null)
                {
                    // Animate-only label (e.g. AnimationBehavior "Click this Label"): scale/fade,
                    // never list-style gray hover/press chrome. Dispatch after the pulse so
                    // MVU rebuild does not tear down the control mid-animation.
                    var hit = new Border
                    {
                        Background = Brushes.Transparent,
                        Child = labelBody,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
                    };
                    if (TryGetDoubleProp(node, "padding", out var labelPad))
                        hit.Padding = new Avalonia.Thickness(labelPad);
                    hit.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
                    {
                        if (!e.GetCurrentPoint(hit).Properties.IsLeftButtonPressed) return;
                        e.Handled = true;
                        var tap = labelTap as StBlock;
                        _ = PlayThenDispatchAsync(hit, labelAnim, tap);
                    }, RoutingStrategies.Tunnel, handledEventsToo: true);
                    control = hit;
                    handlesOwnBoxStyles = true;
                }
                else if (labelTap is not null)
                {
                    // TextBlock alone is not a good hit target; wrap for PointerPressed.
                    var hit = new Border
                    {
                        Background = Brushes.Transparent,
                        Child = labelBody,
                        Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
                    };
                    WireMvuSelectableChrome(
                        hit,
                        idleBackground: Brushes.Transparent,
                        hoverBackground: new SolidColorBrush(Color.Parse("#F2F2F7")),
                        onTap: labelTap);
                    control = hit;
                    handlesOwnBoxStyles = true;
                }
                else
                {
                    control = labelBody;
                }
                break;
            }
            case "Button":
            {
                // HOST_PARITY: ButtonPressedChrome — Fluent Button :pressed is scale(0.98)
                // and ButtonBackgroundPressed. Pin those resources so MAUI fills stay put.
                var bg = ParseBrush(GetProp(node, "backgroundColor"));
                var fg = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"));
                // Unspecified colors follow Mac Catalyst MAUI Button: system-blue text on clear fill.
                var bgBrush = bg ?? Brushes.Transparent;
                var fgBrush = fg ?? new SolidColorBrush(Color.Parse("#007AFF"));
                var isTransparent = IsTransparentBrush(bgBrush);
                var isWhiteFill = bgBrush is SolidColorBrush scb && IsNearWhite(scb.Color) && !isTransparent;
                var declaredBorder = ParseBrush(GetProp(node, "borderColor"));
                var declaredHover = ParseBrush(GetProp(node, "hoveredBackgroundColor"));
                var hasPillRadius = TryGetDoubleProp(node, "cornerRadius", out var pillCr) && pillCr >= 16;
                // White rectangular MAUI buttons get a light stroke; pill / Play-again chrome does not.
                var borderBrush = declaredBorder
                    ?? (isWhiteFill && !hasPillRadius
                        ? (IBrush)new SolidColorBrush(Color.Parse("#C6C6C8"))
                        : Brushes.Transparent);
                var borderThickness = TryGetDoubleProp(node, "borderThickness", out var declaredBt)
                    ? declaredBt
                    : (declaredBorder is not null || (isWhiteFill && !hasPillRadius) ? 1 : 0);
                var btnText = GetProp(node, "text")?.ToString() ?? "Button";
                var imageSource = PropAsString(GetProp(node, "imageSource"));
                var hasImage = !string.IsNullOrWhiteSpace(imageSource);
                var layoutRaw = (PropAsString(GetProp(node, "contentLayout")) ?? "left")
                    .Trim().TrimStart('#').ToLowerInvariant();
                var imageOnTop = layoutRaw is "top" or "bottom";
                var imageAfter = layoutRaw is "right" or "bottom";
                var contentGap = TryGetDoubleProp(node, "contentSpacing", out var declaredGap)
                    ? declaredGap
                    : (imageOnTop ? 0 : 10);
                TextBlock MakeButtonLabel()
                {
                    var fontSize = GetDoubleProp(node, "fontSize", 14);
                    var label = new TextBlock
                    {
                        Text = btnText,
                        Foreground = fgBrush,
                        FontSize = fontSize,
                        FontWeight = HasFlag(node, "bold") ? FontWeight.Bold : FontWeight.Normal,
                        FontStyle = HasFlag(node, "italic") ? FontStyle.Italic : FontStyle.Normal,
                        TextAlignment = TextAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        // MAUI CharacterSpacing is in 1/100 em.
                        LetterSpacing = TryGetDoubleProp(node, "characterSpacing", out var tracking)
                            ? fontSize * tracking / 100.0
                            : 0
                    };
                    if (ResolveWorkspaceFontWithTraits(GetProp(node, "fontFamily") ?? GetProp(node, "font")) is { } btnFont)
                    {
                        label.FontFamily = btnFont.Family;
                        if (!HasFlag(node, "bold") && btnFont.Weight != FontWeight.Normal)
                            label.FontWeight = btnFont.Weight;
                        if (!HasFlag(node, "italic") && btnFont.Style != FontStyle.Normal)
                            label.FontStyle = btnFont.Style;
                    }
                    return label;
                }
                Control btnContent;
                if (hasImage)
                {
                    // MAUI Button ImageSource is visually ~56–64 unless imageWidth:/imageHeight: say otherwise.
                    var iconW = TryGetDoubleProp(node, "imageWidth", out var iw) ? iw : 56;
                    var iconH = TryGetDoubleProp(node, "imageHeight", out var ih) ? ih : 56;
                    Control icon = imageSource!.StartsWith("fonticon:", StringComparison.OrdinalIgnoreCase)
                        ? BuildButtonFontIcon(imageSource, iconW, iconH, fgBrush)
                        : BuildImageVisual(
                            imageSource,
                            width: iconW,
                            height: iconH,
                            tint: ParseBrush(GetProp(node, "tintColor")));
                    if (string.IsNullOrWhiteSpace(btnText))
                    {
                        btnContent = icon;
                    }
                    else
                    {
                        // ContentLayout Top,0 stacks the image above the caption (category tiles).
                        var row = new StackPanel
                        {
                            Orientation = imageOnTop ? Orientation.Vertical : Orientation.Horizontal,
                            Spacing = contentGap,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        var label = MakeButtonLabel();
                        if (imageAfter)
                        {
                            row.Children.Add(label);
                            row.Children.Add(icon);
                        }
                        else
                        {
                            row.Children.Add(icon);
                            row.Children.Add(label);
                        }
                        btnContent = row;
                    }
                }
                else
                {
                    btnContent = MakeButtonLabel();
                }
                // MAUI Padding="20,0" + HeightRequest="44" must not apply uniform 20px vertical pad
                // (that clips the label to ~4px). Prefer full thickness; HeightRequest → MinHeight.
                var btnPadding = TryParseThickness(GetProp(node, "padding"), out var padTh)
                    ? padTh
                    : new Avalonia.Thickness(14, 10);
                var btnMinHeight = TryGetDoubleProp(node, "height", out var btnH)
                    ? btnH
                    : (hasImage ? 56.0 : 44.0);
                var btn = new Button
                {
                    Content = btnContent,
                    Background = bgBrush,
                    Foreground = fgBrush,
                    BorderBrush = borderBrush,
                    BorderThickness = new Avalonia.Thickness(borderThickness),
                    // Honor an explicit cornerRadius: (sample buttons use 8). Otherwise filled buttons stay nearly square.
                    CornerRadius = TryGetDoubleProp(node, "cornerRadius", out var cr)
                        ? new Avalonia.CornerRadius(cr)
                        : new Avalonia.CornerRadius(isWhiteFill || isTransparent ? 8 : 4),
                    Padding = btnPadding,
                    // Match MAUI Button: stretch full width (ImageSource or text).
                    HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Stretch),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    MinHeight = btnMinHeight,
                    MinWidth = TryGetDoubleProp(node, "minimumWidth", out var btnMinW) && btnMinW > 0
                        ? btnMinW
                        : 0,
                    Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
                };
                // Fluent Button already paints hover/press. Pin declared fills; keep idle when MAUI omitted them.
                var hoverBrush = declaredHover ?? bgBrush;
                var pressedBrush = ParseBrush(GetProp(node, "pressedBackgroundColor")) ?? bgBrush;
                ApplyFluentButtonPressChrome(btn, bgBrush, hoverBrush, pressedBrush, fgBrush, borderBrush);
                // MAUI Tonal Pressed is Opacity 0.7. Fluent Button already scales and swaps fill
                // while IsPressed; fade with that same pressed state.
                if (TryGetDoubleProp(node, "pressedOpacity", out var pressOpacity)
                    && pressOpacity > 0 && pressOpacity < 0.999)
                {
                    var idleOpacity = btn.Opacity;
                    btn.PropertyChanged += (_, e) =>
                    {
                        if (e.Property != Button.IsPressedProperty)
                            return;
                        btn.Opacity = btn.IsPressed ? pressOpacity : idleOpacity;
                    };
                }
                // HOST_PARITY: WidgetEnabled — disabled buttons keep the MAUI Disabled fill and caption.
                if (IsWidgetDisabled(node))
                {
                    btn.IsEnabled = false;
                    ApplyDisabledButtonChrome(btn, btnContent, node);
                    btn.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Arrow);
                }
                else
                {
                    var onTap = GetProp(node, "onTap");
                    var animateOnTap = GetProp(node, "animateOnTap");
                    btn.Click += (_, _) =>
                    {
                        if (LiveEditBlocksWidgetTap)
                            return;
                        void DispatchTap()
                        {
                            if (onTap is StBlock tapBlock)
                                EnqueueMvuWork(() => tapBlock.Value());
                            else if (onTap is Action action)
                                EnqueueMvuWork(action);
                        }

                        if (animateOnTap is not null)
                            _ = PlayWidgetAnimationThen(btn, ResolveTapAnimation(animateOnTap), DispatchTap);
                        else
                            DispatchTap();
                    };
                    // HOST_PARITY: MediaPick — MAUI MediaPicker.PickVideosAsync → the platform file picker.
                    if (PropAsString(GetProp(node, "pickMedia"))?.Trim().TrimStart('#') is { Length: > 0 } pickKind &&
                        GetProp(node, "onMediaPicked") is StBlock onPicked)
                    {
                        btn.Click += async (_, _) =>
                        {
                            btn.IsEnabled = false;
                            try
                            {
                                if (await PickMediaAsync(btn, pickKind) is { } picked)
                                    EnqueueMvuWork(() => onPicked.Value(picked));
                            }
                            finally
                            {
                                btn.IsEnabled = true;
                            }
                        };
                    }
                }
                control = btn;
                handlesOwnBoxStyles = true;
                break;
            }
            case "RaisedButton":
            {
                // HOST_PARITY: RaisedButtonPress — face sinks and the shadow fades while held.
                control = BuildRaisedButton(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "ImageButton":
            {
                // MAUI ImageButton — image-only hit target (no filled Button chrome).
                control = BuildImageControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "AvatarView":
            {
                control = BuildAvatarViewControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "DrawingView":
            case "CanvasView":
            {
                // MAUI CommunityToolkit DrawingView (also accepted as CanvasView).
                control = BuildDrawingViewControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "DrawingPreview":
            {
                // MAUI GestureImage strip under DrawingView (snapshot / random-line render).
                control = BuildDrawingPreviewControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "WebView":
            {
                // HOST_PARITY: WebViewSource — MAUI WebView source: (URL or HTML) via WKWebView.
                control = BuildWebViewControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "Video":
            {
                control = BuildVideoControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "TabBar":
            {
                // HOST_PARITY: TabBarSelectionSlide — MAUI TabbedPage bar; pill slides between tabs.
                control = BuildTabBarControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "Ellipse":
            {
                // HOST_PARITY: EllipseShape — MAUI Ellipse fill:/stroke: (not Card cornerRadius stand-in).
                control = BuildEllipseControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "Line":
            {
                // HOST_PARITY: LineShape — MAUI Shapes Line (x1/y1/x2/y2 + stroke).
                control = BuildLineControl(node);
                handlesOwnBoxStyles = true;
                skipOuterSize = true;
                break;
            }
            case "Polygon":
            {
                // HOST_PARITY: PolygonShape — MAUI Shapes Polygon (points + fill/stroke).
                control = BuildPolygonControl(node);
                handlesOwnBoxStyles = true;
                skipOuterSize = true;
                break;
            }
            case "Polyline":
            {
                // HOST_PARITY: PolylineShape — MAUI Shapes Polyline (points + stroke, Aspect).
                control = BuildPolylineControl(node);
                handlesOwnBoxStyles = true;
                skipOuterSize = true;
                break;
            }
            case "GraphicsView":
            {
                // HOST_PARITY: GraphicsViewAnalogClock — MAUI GraphicsDrawable clock, live DateTime.
                control = BuildGraphicsViewControl(node);
                handlesOwnBoxStyles = true;
                // Size stays on the canvas; BuildGraphicsViewControl sets Width/Height on the clock.
                skipOuterSize = true;
                break;
            }
            case "Path":
            {
                control = BuildPathControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "DoughnutChart":
            {
                control = BuildDoughnutChart(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "RadialGaugeChart":
            {
                // HOST_PARITY: RadialGaugeChart
                control = BuildRadialGaugeChart(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "BarGaugeChart":
            {
                // HOST_PARITY: BarGaugeChart
                control = BuildBarGaugeChart(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "EasingCard":
            {
                control = BuildEasingCardControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "EasingTrack":
            {
                control = BuildEasingTrackControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "DatePicker":
            {
                control = BuildDatePickerControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "TimePicker":
            {
                control = BuildTimePickerControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "Picker":
            {
                control = BuildPickerControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "TextField":
            {
                var tb = new TextBox
                {
                    Text = GetProp(node, "text")?.ToString() ?? "",
                    Watermark = GetProp(node, "placeholder")?.ToString() ?? "",
                    MinHeight = 40,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                if (HasFlag(node, "isPassword"))
                    tb.PasswordChar = '•';
                tb.Focusable = true;
                tb.IsHitTestVisible = true;
                // Entry: center one line. MAUI Editor: type from the top of the field.
                // HOST_PARITY: EditorMultilineTop
                var isMultiline = HasFlag(node, "multiline") || HasFlag(node, "acceptsReturn") ||
                                  GetProp(node, "multiline") is true ||
                                  string.Equals(GetProp(node, "multiline")?.ToString(), "true",
                                      StringComparison.OrdinalIgnoreCase);
                tb.VerticalContentAlignment = isMultiline
                    ? VerticalAlignment.Top
                    : VerticalAlignment.Center;
                if (TryParseThickness(GetProp(node, "padding"), out var fieldPadTh))
                    tb.Padding = fieldPadTh;
                else
                    tb.Padding = new Avalonia.Thickness(12, 8);
                if (TryGetDoubleProp(node, "fontSize", out var fieldFs))
                    tb.FontSize = fieldFs;
                if (ResolveWorkspaceFontWithTraits(GetProp(node, "fontFamily") ?? GetProp(node, "font")) is { } fieldFont)
                {
                    tb.FontFamily = fieldFont.Family;
                    if (!HasFlag(node, "bold") && fieldFont.Weight != FontWeight.Normal)
                        tb.FontWeight = fieldFont.Weight;
                    if (!HasFlag(node, "italic") && fieldFont.Style != FontStyle.Normal)
                        tb.FontStyle = fieldFont.Style;
                }
                if (TryGetDoubleProp(node, "characterSpacing", out var fieldTracking))
                    tb.LetterSpacing = tb.FontSize * fieldTracking / 100.0;
                // HOST_PARITY: TextFieldPropertyTrigger — MAUI Trigger Property=IsFocused setters
                // (focusBackgroundColor: / focusForegroundColor: / focusPlaceholderColor:) plus
                // focusBorderColor:. Applied on GotFocus/LostFocus without an MVU round-trip.
                WireTextFieldPropertyTriggerChrome(tb, node, wireFocusHandlers: true);
                RegisterTextFieldFocusKey(tb, node);
                // Avalonia may raise TextChanged when the control is realized; that would
                // re-dispatch the same bound text, rebuild the tree, and freeze the Live window.
                if (GetProp(node, "onChange") is StBlock changeBlock)
                {
                    var lastDispatched = tb.Text ?? "";
                    tb.TextChanged += (_, _) =>
                    {
                        var now = tb.Text ?? "";
                        if (string.Equals(now, lastDispatched, StringComparison.Ordinal))
                            return;
                        lastDispatched = now;
                        EnqueueMvuWork(() => changeBlock.Value(now));
                    };
                }
                // Migrated Entry.Completed / SetFocusOnEntryCompletedBehavior.NextElement →
                // onSubmit: and/or nextFocusKey: (Return / Enter advances focus).
                // Tunnel + handledEventsToo: TextBox/IME can swallow bubble KeyDown on macOS.
                var nextFocusKey = PropAsString(GetProp(node, "nextFocusKey"));
                if (nextFocusKey is not null)
                    nextFocusKey = nextFocusKey.TrimStart('#');
                if (GetProp(node, "onSubmit") is StBlock || !string.IsNullOrWhiteSpace(nextFocusKey))
                {
                    void OnSubmitKey(object? _, KeyEventArgs e)
                    {
                        if (e.Key != Avalonia.Input.Key.Enter && e.Key != Avalonia.Input.Key.Return)
                            return;
                        // Multiline Editor keeps Enter as newline.
                        if (tb.AcceptsReturn)
                            return;
                        e.Handled = true;
                        if (GetProp(node, "onSubmit") is StBlock submitBlock)
                            EnqueueMvuWork(() => submitBlock.Value());
                        if (string.IsNullOrWhiteSpace(nextFocusKey))
                            return;
                        FocusTextFieldByKey(nextFocusKey!);
                    }

                    tb.AddHandler(InputElement.KeyDownEvent, OnSubmitKey,
                        RoutingStrategies.Tunnel, handledEventsToo: true);
                }
                var focusAnim = GetProp(node, "animateOnFocus");
                var blurAnim = GetProp(node, "animateOnBlur");
                var tapAnim = GetProp(node, "animateOnTap");
                // AnimationBehavior EventName=Focused/Unfocused → onFocus:/onBlur: (+ optional chrome anim).
                if (GetProp(node, "onFocus") is StBlock focusBlock || focusAnim is not null)
                {
                    tb.GotFocus += (_, _) =>
                    {
                        if (focusAnim is not null) PlayWidgetAnimation(tb, focusAnim);
                        if (GetProp(node, "onFocus") is StBlock fb)
                            EnqueueMvuWork(() => fb.Value());
                    };
                }
                if (GetProp(node, "onBlur") is StBlock || blurAnim is not null)
                {
                    tb.LostFocus += (_, _) =>
                    {
                        if (blurAnim is not null) PlayWidgetAnimation(tb, blurAnim);
                        // HOST_PARITY: TextFieldFocusChromeInPlacePatch — skip blur while the tree
                        // is replaced; LostFocus from teardown must not clear focusedKey.
                        if (_suppressTextFieldBlurDispatch)
                            return;
                        if (GetProp(node, "onBlur") is StBlock bb)
                            EnqueueMvuWork(() => bb.Value());
                    };
                }
                // AnimateOnTap on Entry → onTap: (+ optional chrome anim).
                if (GetProp(node, "onTap") is StBlock || tapAnim is not null)
                {
                    tb.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
                    {
                        if (!e.GetCurrentPoint(tb).Properties.IsLeftButtonPressed) return;
                        if (LiveEditBlocksWidgetTap) return;
                        var fieldTap = GetProp(node, "onTap") as StBlock;
                        _ = PlayThenDispatchAsync(tb, tapAnim, fieldTap);
                    }, RoutingStrategies.Tunnel, handledEventsToo: true);
                }
                // MAUI Editor parity — AcceptsReturn + wrap (SelectAllTextBehavior sample).
                if (isMultiline)
                {
                    tb.AcceptsReturn = true;
                    tb.TextWrapping = TextWrapping.Wrap;
                    if (!TryGetDoubleProp(node, "height", out _))
                        tb.MinHeight = 120;
                }
                // Migrated SelectAllTextBehavior → selectAllOnFocus: true.
                // Defer past click caret placement so selection is not cleared immediately.
                if (HasFlag(node, "selectAllOnFocus") ||
                    string.Equals(GetProp(node, "selectAllOnFocus")?.ToString(), "true", StringComparison.OrdinalIgnoreCase))
                {
                    tb.GotFocus += (_, _) =>
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (_isClosed || !tb.IsFocused) return;
                            if (string.IsNullOrEmpty(tb.Text)) return;
                            tb.SelectAll();
                        }, Avalonia.Threading.DispatcherPriority.Input);
                    };
                }
                if (TryGetDoubleProp(node, "cornerRadius", out var fieldCr))
                    tb.CornerRadius = new Avalonia.CornerRadius(fieldCr);
                // MAUI SearchBar: rounded field plus a leading magnifier. Placeholder color stays declared.
                control = HasFlag(node, "searchBar")
                    ? WrapSearchChrome(tb, new SolidColorBrush(Color.Parse("#8E8E93")))
                    : tb;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Switch":
            {
                var isOnProp = GetProp(node, "isOn");
                var isOn = isOnProp is true ||
                           (isOnProp is not null && !Equals(isOnProp, false) && HasFlag(node, "isOn"));
                // Explicit false from model must stay off (HasFlag alone is fine; keep clear).
                if (Equals(isOnProp, false)) isOn = false;
                var ts = new ToggleSwitch
                {
                    IsChecked = isOn,
                    MinWidth = 64,
                    MinHeight = 32,
                    VerticalAlignment = VerticalAlignment.Center,
                    // Empty content keeps the track visible; null content can collapse width in Fluent.
                    OnContent = "",
                    OffContent = ""
                };
                var label = GetProp(node, "text")?.ToString();
                if (!string.IsNullOrEmpty(label))
                {
                    ts.OnContent = label;
                    ts.OffContent = label;
                }
                var fg = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"));
                if (fg is not null) ts.Foreground = fg;
                // MAUI IsEnabled — InvertedBoolConverter demo disables the mirror switch.
                if (GetProp(node, "enabled") is false ||
                    (GetProp(node, "enabled") is string enStr &&
                     bool.TryParse(enStr, out var enParsed) && !enParsed) ||
                    HasFlag(node, "disabled"))
                    ts.IsEnabled = false;
                if (GetProp(node, "onChange") is StBlock changeBlock && ts.IsEnabled)
                    ts.IsCheckedChanged += (_, _) => EnqueueMvuWork(() => changeBlock.Value(ts.IsChecked == true));
                control = ts;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Hamburger":
            {
                // MAUI Shell flyout icon: three equal bars, no filled disc.
                var barBrush = ParseBrush(GetProp(node, "color") ?? GetProp(node, "foregroundColor"))
                               ?? new SolidColorBrush(Color.Parse("#0D0D0D"));
                var bars = new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Vertical,
                    Spacing = 5,
                    Background = Brushes.Transparent
                };
                for (var i = 0; i < 3; i++)
                {
                    bars.Children.Add(new Border
                    {
                        Width = 18,
                        Height = 2,
                        CornerRadius = new Avalonia.CornerRadius(1),
                        Background = barBrush
                    });
                }
                var hit = new Border
                {
                    Background = Brushes.Transparent,
                    Padding = new Avalonia.Thickness(12, 10),
                    Child = bars,
                    Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
                };
                if ((GetProp(node, "onTap")) is StBlock hamburgerTap)
                {
                    // Open on release. Press opens the pane under the pointer, and the
                    // same click's release is the light-dismiss that closes it again.
                    hit.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
                    {
                        if (e.InitialPressMouseButton != Avalonia.Input.MouseButton.Left) return;
                        e.Handled = true;
                        if (LiveEditBlocksWidgetTap) return;
                        _ = PlayThenDispatchAsync(hit, GetProp(node, "animateOnTap"), hamburgerTap);
                    }, RoutingStrategies.Tunnel, handledEventsToo: true);
                }
                control = hit;
                handlesOwnBoxStyles = true;
                break;
            }
            case "CheckBox":
            {
                // MAUI CheckBox — prefer Avalonia CheckBox over ToggleSwitch for converter samples.
                var checkedProp = GetProp(node, "isChecked") ?? GetProp(node, "isOn");
                var isChecked = checkedProp is true ||
                                (checkedProp is not null && !Equals(checkedProp, false) &&
                                 (HasFlag(node, "isChecked") || HasFlag(node, "isOn")));
                if (Equals(checkedProp, false)) isChecked = false;
                var cb = new CheckBox
                {
                    IsChecked = isChecked,
                    Content = GetProp(node, "text")?.ToString() ?? "",
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Left)
                };
                var cbFg = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"));
                if (cbFg is not null) cb.Foreground = cbFg;
                if (GetProp(node, "onChange") is StBlock cbChange)
                    cb.IsCheckedChanged += (_, _) => EnqueueMvuWork(() => cbChange.Value(cb.IsChecked == true));
                control = cb;
                handlesOwnBoxStyles = true;
                break;
            }
            case "RadioButton":
            {
                // HOST_PARITY: RadioButtonControl — MAUI RadioButton with optional GroupName + Content caption.
                var checkedProp = GetProp(node, "isChecked") ?? GetProp(node, "isOn");
                var isChecked = checkedProp is true ||
                                (checkedProp is not null && !Equals(checkedProp, false) &&
                                 (HasFlag(node, "isChecked") || HasFlag(node, "isOn")));
                if (Equals(checkedProp, false)) isChecked = false;
                var rb = new Avalonia.Controls.RadioButton
                {
                    IsChecked = isChecked,
                    Content = GetProp(node, "text")?.ToString() ?? "",
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Left)
                };
                var group = PropAsString(GetProp(node, "group") ?? GetProp(node, "groupName"));
                if (!string.IsNullOrWhiteSpace(group))
                    rb.GroupName = group;
                var rbFg = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"));
                if (rbFg is not null) rb.Foreground = rbFg;
                if (GetProp(node, "onChange") is StBlock rbChange)
                {
                    rb.IsCheckedChanged += (_, _) =>
                    {
                        // MVU exclusive groups: only fire when this radio becomes selected.
                        if (rb.IsChecked != true) return;
                        EnqueueMvuWork(() => rbChange.Value(true));
                    };
                }
                control = rb;
                handlesOwnBoxStyles = true;
                break;
            }
            case "CameraView":
            {
                control = BuildOrUpdateCameraView(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "BugBoard":
            {
                control = BuildOrUpdateBugBoard(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "LifeBoard":
            {
                control = BuildOrUpdateLifeBoard(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "ProgressBar":
            {
                // HOST_PARITY: ProgressBarControl
                // MAUI ProgressBar.Progress — determinate fill in [min, max] (default 0..1).
                var min = TryGetDoubleProp(node, "min", out var minV) ? minV
                    : GetDoubleProp(node, "minimum", 0);
                var max = TryGetDoubleProp(node, "max", out var maxV) ? maxV
                    : GetDoubleProp(node, "maximum", 1);
                if (max < min) (min, max) = (max, min);
                var progress = TryGetDoubleProp(node, "progress", out var progV) ? progV
                    : GetDoubleProp(node, "value", min);
                progress = Math.Clamp(progress, min, max);
                var barHeight = GetDoubleProp(node, "height", 8);
                var bar = new ProgressBar
                {
                    Minimum = min,
                    Maximum = max,
                    Value = progress,
                    Height = Math.Max(4, barHeight),
                    MinHeight = Math.Max(4, barHeight),
                    HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Stretch),
                    IsHitTestVisible = false
                };
                var fill = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"));
                if (fill is not null)
                    bar.Foreground = fill;
                if (TryGetDoubleProp(node, "width", out var barW) && barW > 0)
                {
                    bar.Width = barW;
                    bar.HorizontalAlignment = HorizontalAlignment.Center;
                }
                control = bar;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Spinner":
            case "ActivityIndicator":
            {
                // HOST_PARITY: ActivityIndicatorIsRunning — MAUI IsRunning circular spinner (Spinner kind).
                // Use an asymmetric glyph (not a dashed ellipse) so rotation is obvious.
                var running = GetProp(node, "isRunning") is true || HasFlag(node, "isRunning");
                if (Equals(GetProp(node, "isRunning"), false))
                    running = false;
                var accent = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"))
                             ?? new SolidColorBrush(Color.Parse("#512BD4"));
                var glyph = new TextBlock
                {
                    Text = "⟳",
                    FontSize = 32,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = accent,
                    Width = 36,
                    Height = 36,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Center),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false,
                    IsVisible = running
                };
                if (running)
                    StartIndeterminateSpin(glyph);

                control = glyph;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Slider":
            {
                control = BuildOrUpdateSlider(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "Stepper":
            {
                // HOST_PARITY: StepperControl
                var min = GetDoubleProp(node, "min", 0);
                var max = GetDoubleProp(node, "max", 1);
                if (max < min) (min, max) = (max, min);
                var step = GetDoubleProp(node, "increment", 1);
                if (step <= 0) step = 1;
                var value = Math.Clamp(GetDoubleProp(node, "value", min), min, max);
                var valueLabel = new TextBlock
                {
                    Text = FormatStepperValue(value),
                    MinWidth = 48,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.Parse("#1C1C1E"))
                };
                var row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Left)
                };
                Button MakeStepButton(string caption) => new()
                {
                    Content = caption,
                    MinWidth = 36,
                    MinHeight = 32,
                    Padding = new Avalonia.Thickness(8, 4)
                };
                var minus = MakeStepButton("−");
                var plus = MakeStepButton("+");
                void EmitStep(double next)
                {
                    next = Math.Clamp(next, min, max);
                    // Avoid float drift past max (e.g. 0.9 + 0.1).
                    if (Math.Abs(next - max) < step * 0.01) next = max;
                    if (Math.Abs(next - min) < step * 0.01) next = min;
                    value = next;
                    valueLabel.Text = FormatStepperValue(value);
                    if (GetProp(node, "onChange") is StBlock stepChange)
                        EnqueueMvuWork(() => stepChange.Value(value));
                }
                minus.Click += (_, _) => EmitStep(value - step);
                plus.Click += (_, _) => EmitStep(value + step);
                row.Children.Add(minus);
                row.Children.Add(valueLabel);
                row.Children.Add(plus);
                control = row;
                handlesOwnBoxStyles = true;
                break;
            }
            case "ListView":
            {
                // MAUI ListView-like rows: white cells, hairline separators, gray selection.
                var sp = new StackPanel { Spacing = 0 };
                var onSelect = (GetProp(node, "onSelect") ?? GetProp(node, "onTap")) as StBlock;
                var selected = GetProp(node, "selectedItem")?.ToString();
                var itemFg = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"))
                    ?? new SolidColorBrush(Color.Parse("#1C1C1E")); // MAUI Mac Catalyst list primary
                if (GetProp(node, "items") is IEnumerable<object?> items)
                {
                    var list = items.ToList();
                    for (var i = 0; i < list.Count; i++)
                    {
                        var item = list[i];
                        var label = item?.ToString() ?? "";
                        var isSelected = !string.IsNullOrEmpty(selected) &&
                            string.Equals(label, selected, StringComparison.Ordinal);
                        // Selected is darker than hover so the active row stays distinct.
                        var idleBg = new SolidColorBrush(Color.Parse(isSelected ? "#D1D1D6" : "#FFFFFF"));
                        var hoverBg = new SolidColorBrush(Color.Parse(isSelected ? "#C7C7CC" : "#F2F2F7"));
                        var row = new Border
                        {
                            Background = idleBg,
                            BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
                            BorderThickness = new Avalonia.Thickness(0, 0, 0, i == list.Count - 1 ? 0 : 1),
                            Padding = new Avalonia.Thickness(16, 12),
                            MinHeight = 44,
                            HorizontalAlignment = HorizontalAlignment.Stretch,
                            Cursor = onSelect is not null
                                ? new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
                                : Avalonia.Input.Cursor.Default,
                            Child = new TextBlock
                            {
                                Text = label,
                                FontSize = 17,
                                Foreground = itemFg,
                                VerticalAlignment = VerticalAlignment.Center
                            }
                        };
                        WireMvuSelectableChrome(
                            row,
                            idleBackground: idleBg,
                            hoverBackground: hoverBg,
                            onTap: onSelect is null ? null : (object)new Action(() => onSelect.Value(item)),
                            animateOnTap: GetProp(node, "animateOnTap"));
                        sp.Children.Add(row);
                    }
                }
                // Scroll when the parent gives a bounded height (DockPanel fill / Flyout detail).
                var listScroll = new ScrollViewer
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                    VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                    Content = new Border
                    {
                        Background = new SolidColorBrush(Color.Parse("#FFFFFF")),
                        BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
                        BorderThickness = new Avalonia.Thickness(0, 1, 0, 1),
                        CornerRadius = new Avalonia.CornerRadius(0),
                        ClipToBounds = true,
                        Child = sp
                    }
                };
                ApplyRetainedScrollOffset(listScroll);
                control = listScroll;
                handlesOwnBoxStyles = true;
                break;
            }
            case "DockPanel":
            {
                // MAUI DockLayout stand-in: dock: #top/#bottom/#left/#right on children;
                // last undocked (or dock: #fill/#center) child fills the remainder.
                // Spacing mirrors MAUI HorizontalSpacing / VerticalSpacing (gaps between chips).
                var lastFill = GetProp(node, "lastChildFill") is not false;
                // HOST_PARITY: DockPanelSpacingZero
                // spacing: 0 is an explicit gap. Unset spacing keeps MAUI DockLayout defaults 15 / 10.
                var hasSpacing = GetProp(node, "spacing") is not null;
                var gap = GetDoubleProp(node, "spacing", 0);
                var hGap = GetProp(node, "horizontalSpacing") is not null
                    ? GetDoubleProp(node, "horizontalSpacing", 0)
                    : (hasSpacing ? gap : 15);
                var vGap = GetProp(node, "verticalSpacing") is not null
                    ? GetDoubleProp(node, "verticalSpacing", 0)
                    : (hasSpacing ? gap : 10);
                // equalChildren: true → side-by-side star columns (equal-width buttons).
                if (HasFlag(node, "equalChildren") || GetProp(node, "equalChildren") is true)
                {
                    var eqGap = gap > 0 ? gap : (hGap > 0 ? Math.Min(hGap, 8) : 5);
                    var eq = new Grid
                    {
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        ColumnDefinitions = new ColumnDefinitions()
                    };
                    for (var i = 0; i < node.Children.Count; i++)
                    {
                        if (i > 0)
                            eq.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(eqGap, GridUnitType.Pixel)));
                        eq.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
                    }
                    var col = 0;
                    foreach (var c in node.Children)
                    {
                        var child = BuildControl(c);
                        // MAUI Grid * columns: buttons stretch; Image/Label stay centered in the cell.
                        var defaultHa = c.Kind is "Image" or "ImageButton" or "Label"
                            ? HorizontalAlignment.Center
                            : HorizontalAlignment.Stretch;
                        child.HorizontalAlignment = ResolveHorizontalAlignment(c, defaultHa);
                        // Star rows (Calculator): stretch hit targets; otherwise center in the cell.
                        child.VerticalAlignment = c.Kind is "Button" or "ImageButton"
                            ? VerticalAlignment.Stretch
                            : VerticalAlignment.Center;
                        Grid.SetColumn(child, col);
                        eq.Children.Add(child);
                        col += 2;
                    }
                    control = eq;
                    break;
                }
                // Toolbar / stack-row docks wrap height (MAUI). Stretch only when fillHeight:.
                var fillHeight = GetProp(node, "height") is not null || GetProp(node, "fillHeight") is true;
                var panel = new DockPanel
                {
                    LastChildFill = lastFill,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = fillHeight ? VerticalAlignment.Stretch : VerticalAlignment.Top,
                    // Finite viewport for fill-child ScrollViewers (AppShell Menu/Back + sample).
                    ClipToBounds = true
                };
                foreach (var c in node.Children)
                {
                    var child = BuildControl(c);
                    var dockRaw = GetProp(c, "dock");
                    var dockName = dockRaw is StSymbol sym
                        ? sym.Name
                        : dockRaw?.ToString()?.TrimStart('#');
                    Dock? edge = null;
                    if (!string.IsNullOrWhiteSpace(dockName) &&
                        !dockName.Equals("fill", StringComparison.OrdinalIgnoreCase) &&
                        !dockName.Equals("center", StringComparison.OrdinalIgnoreCase))
                    {
                        edge = dockName.ToLowerInvariant() switch
                        {
                            "top" => Dock.Top,
                            "bottom" => Dock.Bottom,
                            "left" => Dock.Left,
                            "right" => Dock.Right,
                            _ => null
                        };
                        if (edge is { } d)
                        {
                            DockPanel.SetDock(child, d);
                            // Side chips wrap to content width — Stretch on Label/Image zeroed
                            // right-docked "Current page" / "1 page" under LastChildFill titles.
                            if (d is Dock.Left or Dock.Right)
                            {
                                child.VerticalAlignment = ResolveDockSideVerticalAlignment(c);
                                child.HorizontalAlignment = c.Kind is "Label" or "Image" or "ImageButton"
                                    ? (d == Dock.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left)
                                    : HorizontalAlignment.Stretch;
                            }
                            else if (d is Dock.Top or Dock.Bottom)
                            {
                                child.HorizontalAlignment = HorizontalAlignment.Stretch;
                            }
                        }
                    }
                    else
                    {
                        child.HorizontalAlignment = ResolveHorizontalAlignment(c, HorizontalAlignment.Stretch);
                        child.VerticalAlignment = ResolveVerticalAlignment(c, VerticalAlignment.Stretch);
                    }

                    // Leave visible canvas between chips (otherwise purple regions fuse).
                    child.Margin = edge switch
                    {
                        Dock.Top => new Avalonia.Thickness(0, 0, 0, vGap),
                        Dock.Bottom => new Avalonia.Thickness(0, vGap, 0, 0),
                        Dock.Left => new Avalonia.Thickness(0, 0, hGap, 0),
                        Dock.Right => new Avalonia.Thickness(hGap, 0, 0, 0),
                        _ => new Avalonia.Thickness(0)
                    };
                    panel.Children.Add(child);
                }
                control = panel;
                break;
            }
            case "Image":
            {
                control = BuildImageControl(node);
                handlesOwnBoxStyles = true;
                break;
            }
            case "Spacer":
            {
                // Empty flex spacer, or a painted BoxView stand-in when backgroundColor:/size set.
                var minLen = GetDoubleProp(node, "minLength", 12);
                var spacerBg = ParseBrush(GetProp(node, "backgroundColor") ?? GetProp(node, "color"));
                var spacer = new Border
                {
                    MinWidth = minLen,
                    MinHeight = minLen,
                    Background = spacerBg ?? Brushes.Transparent,
                    CornerRadius = ParseCornerRadiusProp(GetProp(node, "cornerRadius"), 0),
                    HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Stretch),
                    VerticalAlignment = ResolveVerticalAlignment(node, VerticalAlignment.Stretch)
                };
                if (TryGetDoubleProp(node, "width", out var spacerW) && spacerW > 0)
                    spacer.Width = spacerW;
                if (TryGetDoubleProp(node, "height", out var spacerH) && spacerH > 0)
                    spacer.Height = spacerH;
                control = spacer;
                handlesOwnBoxStyles = true;
                break;
            }
            case "Grid":
            {
                // HOST_PARITY: GridCellDescendants — cell children wrap; nested labels keep title + description.
                control = BuildStarGrid(node);
                break;
            }
            default:
                control = new TextBlock { Text = $"[{node.Kind}]" };
                break;
        }

        // Layout containers build no tap target of their own (ListView row Grid, Overlay tile).
        if (node.Kind is "Grid" or "Overlay" or "DockPanel"
            && (GetProp(node, "onTap") ?? GetProp(node, "onLongPress")) is not null)
        {
            var tapTarget = new Border
            {
                Background = Brushes.Transparent,
                Child = control,
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
                HorizontalAlignment = control.HorizontalAlignment,
                VerticalAlignment = control.VerticalAlignment
            };
            control.HorizontalAlignment = HorizontalAlignment.Stretch;
            control.VerticalAlignment = VerticalAlignment.Stretch;
            WireMvuSelectableChrome(
                tapTarget,
                idleBackground: Brushes.Transparent,
                hoverBackground: Brushes.Transparent,
                onTap: GetProp(node, "onTap"),
                animateOnTap: GetProp(node, "animateOnTap"),
                onLongPress: GetProp(node, "onLongPress"));
            control = tapTarget;
        }

        Control result = control;
        if (!handlesOwnBoxStyles)
        {
            var bg = ParseVerticalBrush(node) ?? ParseBrush(GetProp(node, "backgroundColor"));
            var hasPadding = TryParseThickness(GetProp(node, "padding"), out var padTh)
                || TryGetDoubleProp(node, "padding", out _);
            if (!TryParseThickness(GetProp(node, "padding"), out padTh)
                && TryGetDoubleProp(node, "padding", out var padding))
                padTh = new Avalonia.Thickness(padding);
            var hasCornerRadius = TryGetDoubleProp(node, "cornerRadius", out var cornerRadius);

            if (bg is not null || hasPadding || hasCornerRadius)
            {
                var wrapper = new Border { Child = control };
                if (bg is not null) wrapper.Background = bg;
                if (hasPadding) wrapper.Padding = padTh;
                if (hasCornerRadius) wrapper.CornerRadius = new Avalonia.CornerRadius(cornerRadius);
                result = wrapper;
            }
        }

        if (!skipOuterSize)
        {
            if (TryGetDoubleProp(node, "width", out var width)) result.Width = width;
            if (TryGetDoubleProp(node, "minHeight", out var minHeight))
                result.MinHeight = Math.Max(result.MinHeight, minHeight);
            if (TryGetDoubleProp(node, "height", out var height))
            {
                // MAUI Button HeightRequest is a minimum; fixing Height + large Padding clips text
                // (BugSweeper Play again: padding 20,0 / height 44).
                // Button and TextField height: is a minimum. A fixed Height clips the caret
                // (SearchBar height 36 + padding leaves the editor with no hit target).
                if (string.Equals(node.Kind, "Button", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(node.Kind, "TextField", StringComparison.OrdinalIgnoreCase))
                    result.MinHeight = Math.Max(result.MinHeight, height);
                else
                    result.Height = height;
            }
        }
        if (TryParseThickness(GetProp(node, "margin"), out var widgetMargin))
            result.Margin = widgetMargin;
        if (TryGetDoubleProp(node, "opacity", out var opacity)) result.Opacity = Math.Clamp(opacity, 0.0, 1.0);
        ApplyWidgetTransform(result, node);
        // HOST_PARITY: PageFlowDirection — MAUI FlowDirection RightToLeft mirrors the page.
        var flow = PropAsString(GetProp(node, "flowDirection"))?.Trim().TrimStart('#') ?? "";
        if (flow.Equals("rtl", StringComparison.OrdinalIgnoreCase) ||
            flow.Equals("rightToLeft", StringComparison.OrdinalIgnoreCase))
            result.FlowDirection = FlowDirection.RightToLeft;
        else if (flow.Equals("ltr", StringComparison.OrdinalIgnoreCase) ||
                 flow.Equals("leftToRight", StringComparison.OrdinalIgnoreCase))
            result.FlowDirection = FlowDirection.LeftToRight;
        // MAUI IsVisible — false collapses (no layout space). Prefer over opacity: 0.
        if (TryGetVisibleProp(node, out var isVisible))
            result.IsVisible = isVisible;
        // MAUI IsEnabled — false blocks input (StateContainer animation buttons, etc.).
        if (GetProp(node, "enabled") is false ||
            (GetProp(node, "enabled") is string enabledStr &&
             bool.TryParse(enabledStr, out var enabledParsed) && !enabledParsed))
            result.IsEnabled = false;
        else if (GetProp(node, "enabled") is true)
            result.IsEnabled = true;

        RegisterAnimationTarget(node, result);
        LiveEditMark.SetNode(result, node);
        return result;
    }

    private bool LiveEditBlocksWidgetTap => _editUiToggle.IsChecked == true;

    private void PublishScene(StWidgetNode node)
    {
        try
        {
            ScenePushed?.Invoke(LiveSceneCodec.ToSceneCommand(node));
        }
        catch
        {
            // A mirror frame must not break the desktop render.
        }
    }

    private void OnLiveEditPointer(object? sender, PointerPressedEventArgs e)
    {
        if (_editUiToggle.IsChecked != true || e.Source is not Visual visual)
            return;

        if (!TryPickLiveEditTarget(visual, out var control, out var liveNode))
            return;

        e.Handled = true;
        var origin = OriginOf(liveNode);
        var copies = LiveCopiesOf(origin);
        var occurrence = Math.Max(0, copies.FindIndex(c =>
            ReferenceEquals(c, control) || c.IsVisualAncestorOf(control) || control.IsVisualAncestorOf(c)));
        LiveEditMark.SetNode(control, liveNode);

        _editSelection = origin;
        _editOccurrence = occurrence;
        var chain = CallChainToUniqueCaller(liveNode);
        _editCopyOnly = false;
        ApplyLiveSelectionHighlight();
        _editTarget.Text = $"{liveNode.Kind} in {liveNode.OriginSelector}";
        OpenPropertySheet(e.GetPosition(this), copies.Count, chain, IsReturnedWidget(liveNode));
    }

    /// <summary>
    /// Prefer the Card under the pointer so a click on a child Label still selects the Card.
    /// </summary>
    private bool TryPickLiveEditTarget(Visual source, out Control control, out StWidgetNode liveNode)
    {
        control = null!;
        liveNode = null!;
        Control? innermost = null;
        StWidgetNode? innermostNode = null;
        Control? tapCard = null;
        StWidgetNode? tapCardNode = null;

        for (Visual? current = source; current is not null; current = current.GetVisualParent())
        {
            if (current is not Control candidate)
                continue;
            var node = LiveEditMark.GetNode(candidate);
            if (node is null || node.OriginIndex < 0 || string.IsNullOrEmpty(node.OriginSelector))
                continue;

            innermost ??= candidate;
            innermostNode ??= node;
            if (string.Equals(node.Kind, "Card", StringComparison.Ordinal) && GetProp(node, "onTap") is not null)
            {
                tapCard = candidate;
                tapCardNode = node;
            }
        }

        var picked = tapCard ?? innermost;
        var pickedNode = tapCardNode ?? innermostNode;
        if (picked is null || pickedNode is null)
            return false;

        var origin = (pickedNode.OriginClass ?? _appClass.Name, pickedNode.OriginSelector!, pickedNode.OriginIndex);
        var copies = LiveCopiesOf(origin);
        var occurrence = Math.Max(0, copies.FindIndex(c =>
            ReferenceEquals(c, picked) || c.IsVisualAncestorOf(picked) || picked.IsVisualAncestorOf(c)));
        control = copies.ElementAtOrDefault(occurrence) ?? picked;
        liveNode = ResolveLiveTreeNode(pickedNode, occurrence) ?? pickedNode;
        return true;
    }

    private (string, string, int) OriginOf(StWidgetNode n) => (n.OriginClass ?? _appClass.Name, n.OriginSelector ?? "", n.OriginIndex);

    /// <summary>
    /// Map a possibly stale mark (from before the last in-place diff) onto the current <see cref="_liveRootNode"/>.
    /// </summary>
    private StWidgetNode? ResolveLiveTreeNode(StWidgetNode marked, int occurrence)
    {
        if (_liveRootNode is null)
            return null;
        if (FindParentNode(_liveRootNode, marked) is not null || ReferenceEquals(_liveRootNode, marked))
            return marked;
        var want = OriginOf(marked);
        var matches = new List<StWidgetNode>();
        void Walk(StWidgetNode n)
        {
            if (OriginOf(n) == want)
                matches.Add(n);
            foreach (var c in n.Children)
                Walk(c);
        }
        Walk(_liveRootNode);
        if (matches.Count == 0)
            return null;
        return matches[Math.Min(Math.Max(0, occurrence), matches.Count - 1)];
    }

    /// <summary>
    /// The method calls between the nearest caller that is drawn once and <paramref name="node"/>, outermost first.
    /// Null when a step cannot be pointed at (no parent widget, or the node is not in the rendered tree).
    /// </summary>
    private List<LiveWidgetInvocation>? CallChainToUniqueCaller(StWidgetNode node)
    {
        if (_liveRootNode is null)
            return null;
        var parents = new Dictionary<StWidgetNode, StWidgetNode>(ReferenceEqualityComparer.Instance);
        var counts = new Dictionary<(string, string, int), int>();
        void Walk(StWidgetNode n)
        {
            var key = OriginOf(n);
            counts[key] = counts.GetValueOrDefault(key) + 1;
            foreach (var c in n.Children)
            {
                parents[c] = n;
                Walk(c);
            }
        }
        Walk(_liveRootNode);

        var chain = new List<LiveWidgetInvocation>();
        var current = node;
        while (true)
        {
            var (cls, sel, _) = OriginOf(current);
            var root = current;
            while (parents.TryGetValue(root, out var up) && OriginOf(up).Item1 == cls && OriginOf(up).Item2 == sel)
                root = up;
            if (!parents.TryGetValue(root, out var parent) || parent.OriginIndex < 0 || string.IsNullOrEmpty(parent.OriginSelector))
                return null;
            var (pCls, pSel, pIdx) = OriginOf(parent);
            var position = parent.Children.FindIndex(c => ReferenceEquals(c, root));
            if (position < 0)
                return null;
            chain.Add(new LiveWidgetInvocation(cls, sel, new LiveWidgetCallSite(pCls, pSel, pIdx, position, parent.Children.Count)));
            if (counts.GetValueOrDefault(OriginOf(parent)) <= 1)
                break;
            current = parent;
        }
        chain.Reverse();
        return chain;
    }

    /// <summary>Values that <c>styles</c> rules gave the selected copy in the last render.</summary>
    private IReadOnlyList<LiveStyledValue> StyledValuesOfSelection()
    {
        if (_editSelection is not { } sel || _liveRootNode is null)
            return [];
        var matches = new List<StWidgetNode>();
        void Walk(StWidgetNode n)
        {
            if (OriginOf(n) == (sel.ClassName, sel.Selector, sel.Index))
                matches.Add(n);
            foreach (var c in n.Children)
                Walk(c);
        }
        Walk(_liveRootNode);
        if (matches.Count == 0)
            return [];
        var node = matches[Math.Min(_editOccurrence, matches.Count - 1)];
        return node.StyleSources
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => new LiveStyledValue(kv.Key, LiveWidgetSource.FormatLiteral(node.Props.GetValueOrDefault(kv.Key)), kv.Value))
            .ToList();
    }

    /// <summary>How many times the rendered screen calls <paramref name="selector"/> (each call draws one copy of its widgets).</summary>
    private int CopiesOfMethod(string className, string selector)
    {
        if (_liveRootNode is null)
            return 1;
        var count = 0;
        void Walk(StWidgetNode n, bool parentInMethod)
        {
            var (cls, sel, _) = OriginOf(n);
            var inMethod = cls == className && sel == selector;
            if (inMethod && !parentInMethod)
                count++;
            foreach (var c in n.Children)
                Walk(c, inMethod);
        }
        Walk(_liveRootNode, false);
        return Math.Max(1, count);
    }

    /// <summary>True when <paramref name="node"/> is the widget its method returns, so the caller can send it overrides.</summary>
    private bool IsReturnedWidget(StWidgetNode node)
    {
        var parent = FindParentNode(_liveRootNode, node);
        return parent is not null && OriginOf(parent) is var (pc, ps, _) && (pc, ps) != (OriginOf(node).Item1, OriginOf(node).Item2);
    }

    private static StWidgetNode? FindParentNode(StWidgetNode? root, StWidgetNode target)
    {
        if (root is null)
            return null;
        foreach (var child in root.Children)
        {
            if (ReferenceEquals(child, target))
                return root;
            var found = FindParentNode(child, target);
            if (found is not null)
                return found;
        }
        return null;
    }

    private void OpenPropertySheet(Point clickInWindow, int sharedCount, List<LiveWidgetInvocation>? chain, bool isReturnedWidget)
    {
        if (_editSelection is not { } sel)
            return;
        var isNew = _propertySheet is null;
        if (_propertySheet is null)
        {
            _propertySheet = new LivePropertySheetWindow(_workspace)
            {
                OpenMethod = OpenMethod,
                CopiesOf = CopiesOfMethod,
                StyledValues = StyledValuesOfSelection,
                AppClassName = _appClass.Name
            };
            _propertySheet.ScopeChanged += copyOnly =>
            {
                _editCopyOnly = copyOnly;
                ApplyLiveSelectionHighlight();
            };
            _propertySheet.Detached += newSelector =>
            {
                if (_editSelection is not { } current)
                    return;
                _editSelection = (current.ClassName, newSelector, current.Index);
                _editOccurrence = 0;
                _editCopyOnly = false;
                _editTarget.Text = $"Own copy: {newSelector}";
            };
            _propertySheet.Closed += (_, _) =>
            {
                _propertySheet = null;
                ClearLiveSelection();
            };
            _propertySheet.Flattened += message => Dispatcher.UIThread.Post(() => _editTarget.Text = message);
        }
        _propertySheet.Load(sel.ClassName, sel.Selector, sel.Index, sharedCount, chain, isReturnedWidget, _editCopyOnly);
        if (isNew)
        {
            var screen = this.PointToScreen(clickInWindow);
            _propertySheet.WindowStartupLocation = WindowStartupLocation.Manual;
            _propertySheet.Position = new PixelPoint(screen.X + 24, Math.Max(0, screen.Y - 40));
            _propertySheet.Show(this);
        }
    }

    private void ClearLiveSelection()
    {
        _editSelection = null;
        foreach (var c in _editHighlighted)
            AdornerLayer.SetAdorner(c, null);
        _editHighlighted.Clear();
        if (_editUiToggle.IsChecked == true)
            _editTarget.Text = "Click a widget to select it and edit its properties";
    }

    /// <summary>Every on-screen control built by the selected source widget, outermost wrapper first, in visual order.</summary>
    private List<Control> LiveSelectionCopies()
        => _editSelection is { } sel ? LiveCopiesOf(sel) : new List<Control>();

    private List<Control> LiveCopiesOf((string ClassName, string Selector, int Index) sel)
    {
        var copies = new List<Control>();
        if (_host.Child is null)
            return copies;
        foreach (var control in _host.Child.GetSelfAndVisualDescendants().OfType<Control>())
        {
            var node = LiveEditMark.GetNode(control);
            if (node is null
                || node.OriginIndex != sel.Index
                || !string.Equals(node.OriginSelector, sel.Selector, StringComparison.Ordinal)
                || !string.Equals(node.OriginClass ?? _appClass.Name, sel.ClassName, StringComparison.Ordinal))
                continue;
            // Wrappers (margin borders, gesture hosts) carry the same node as the control inside them.
            if (copies.Any(h => h.IsVisualAncestorOf(control) || control.IsVisualAncestorOf(h)))
                continue;
            copies.Add(control);
        }
        return copies;
    }

    /// <summary>Outline only the clicked copy; the sheet says when a change reaches other copies too.</summary>
    private void ApplyLiveSelectionHighlight()
    {
        foreach (var c in _editHighlighted)
            AdornerLayer.SetAdorner(c, null);
        _editHighlighted.Clear();
        var copies = LiveSelectionCopies();
        if (copies.Count == 0)
            return;
        var selected = copies[Math.Min(_editOccurrence, copies.Count - 1)];
        AdornerLayer.SetAdorner(selected, new Border
        {
            BorderBrush = new SolidColorBrush(Color.Parse("#0A84FF")),
            BorderThickness = new Avalonia.Thickness(2),
            Background = new SolidColorBrush(Color.Parse("#160A84FF")),
            IsHitTestVisible = false
        });
        _editHighlighted.Add(selected);
    }

    /// <summary>After a redraw, move the outline to the new controls and refresh the sheet if the edit came from elsewhere.</summary>
    private void RefreshLiveSelectionAfterRender()
    {
        if (_editSelection is null)
            return;
        ApplyLiveSelectionHighlight();
        if (_propertySheet is { IsEditingText: false } sheet)
            sheet.Reload();
    }

    private void RegisterAnimationTarget(StWidgetNode node, Control control)
    {
        var keyRaw = GetProp(node, "animationKey");
        if (keyRaw is null) return;
        var key = keyRaw is StSymbol sym ? sym.Name : keyRaw.ToString();
        if (string.IsNullOrWhiteSpace(key)) return;
        var spec = GetProp(node, "animate") ?? GetProp(node, "animateOnTap");
        _animationTargets[key] = (control, spec);
    }

    /// <summary>
    /// Host chrome for AnimationBehavior and MVU chrome animations:
    /// scalePulse / scaleTo / fadePulse / fadeTo / slideUp / slideDown /
    /// slideInFromRight / slideInFromLeft / colorTo / vibrate from a ST dict
    /// or a zero-arg animation block that returns that dict.
    /// <c>#{ #kind -> #scalePulse. #to -> 1.2. #ms -> 100 }</c>
    /// <c>#{ #kind -> #vibrate. #ms -> 2000 }</c>
    /// </summary>
    private Task PlayWidgetAnimation(Control control, object? spec)
    {
        spec = ResolveTapAnimation(spec);
        if (!TryParseAnimationSpec(spec, out var kind, out var to, out var ms))
            return Task.CompletedTask;
        return RunWidgetAnimationAsync(control, kind, to, ms, spec);
    }

    /// <summary>
    /// Tap order: if the animation property is a block or spec, run that animation
    /// first, then the remainder of <c>onTap:</c>.
    /// </summary>
    private async Task PlayThenDispatchAsync(Control control, object? spec, StBlock? tap)
    {
        if (LiveEditBlocksWidgetTap)
            return;
        await PlayWidgetAnimation(control, spec);
        if (_isClosed || LiveEditBlocksWidgetTap || tap is null) return;
        EnqueueMvuWork(() => tap.Value());
    }

    /// <summary>
    /// <c>animateOnTap:</c> may be an Anim dict or a block. A block is the first
    /// action of the tap and must return the spec the host plays.
    /// </summary>
    private static object? ResolveTapAnimation(object? raw)
    {
        if (raw is StBlock block)
        {
            try
            {
                return block.Value();
            }
            catch
            {
                return null;
            }
        }
        return raw;
    }

    private static bool TryParseAnimationSpec(
        object? raw,
        out string kind,
        out double to,
        out int ms,
        out double? pressedOpacity)
    {
        kind = "scalePulse";
        to = 1.2;
        ms = 100;
        pressedOpacity = null;
        raw = ResolveTapAnimation(raw);
        if (raw is null || raw is false) return false;
        if (raw is not Dictionary<object, object?> dict) return false;

        object? Get(string name)
        {
            foreach (var kv in dict)
            {
                var k = kv.Key is StSymbol s ? s.Name : kv.Key?.ToString();
                if (string.Equals(k, name, StringComparison.OrdinalIgnoreCase))
                    return kv.Value;
            }
            return null;
        }

        var kindRaw = Get("kind");
        if (kindRaw is not null)
            kind = (kindRaw is StSymbol ks ? ks.Name : kindRaw.ToString()) ?? kind;

        var toRaw = Get("to");
        if (toRaw is not null)
            to = Convert.ToDouble(toRaw);

        var msRaw = Get("ms") ?? Get("length");
        if (msRaw is not null)
            ms = Math.Max(1, Convert.ToInt32(msRaw));

        var opacityRaw = Get("opacity");
        if (opacityRaw is not null)
            pressedOpacity = Convert.ToDouble(opacityRaw);

        return true;
    }

    private static bool TryParseAnimationSpec(object? raw, out string kind, out double to, out int ms)
        => TryParseAnimationSpec(raw, out kind, out to, out ms, out _);

    private async Task RunWidgetAnimationAsync(Control control, string kind, double to, int ms, object? rawSpec = null)
    {
        try
        {
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (_isClosed) return;
                await PlayWidgetAnimationCoreAsync(control, kind, to, ms, rawSpec).ConfigureAwait(true);
            }).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Animation is chrome; never break MVU for a missed frame.
        }
    }

    /// <summary>UI-thread animation switch (safe to call recursively for parallel/sequence).</summary>
    private async Task PlayWidgetAnimationCoreAsync(
        Control control,
        string kind,
        double to,
        int ms,
        object? rawSpec)
    {
        var normalized = kind.TrimStart('#').ToLowerInvariant();
        switch (normalized)
        {
            case "scalepulse":
            {
                TryGetAnimDictString(rawSpec, "easing", out var scalePulseEasing);
                await AnimateScaleAsync(control, 1.0, to, ms, scalePulseEasing).ConfigureAwait(true);
                await AnimateScaleAsync(control, to, 1.0, ms, scalePulseEasing).ConfigureAwait(true);
                break;
            }
            case "scaleto":
            {
                TryGetAnimDictString(rawSpec, "easing", out var scaleToEasing);
                var fromScale = GetCurrentScale(control);
                if (TryGetAnimDictValue(rawSpec, "from", out var fromScaleRaw) && fromScaleRaw is not null)
                    fromScale = Convert.ToDouble(fromScaleRaw);
                var scaleTx = EnsureScaleTransform(control);
                scaleTx.ScaleX = fromScale;
                scaleTx.ScaleY = fromScale;
                await AnimateScaleAsync(control, fromScale, to, ms, scaleToEasing).ConfigureAwait(true);
                break;
            }
            case "fadepulse":
            {
                TryGetAnimDictString(rawSpec, "easing", out var fadePulseEasing);
                var original = control.Opacity;
                await AnimateOpacityAsync(control, original, to, ms, fadePulseEasing).ConfigureAwait(true);
                await AnimateOpacityAsync(control, to, original, ms, fadePulseEasing).ConfigureAwait(true);
                break;
            }
            case "fadeto":
            {
                TryGetAnimDictString(rawSpec, "easing", out var fadeToEasing);
                var fromOpacity = control.Opacity;
                if (TryGetAnimDictValue(rawSpec, "from", out var fromOpacityRaw) && fromOpacityRaw is not null)
                    fromOpacity = Convert.ToDouble(fromOpacityRaw);
                control.Opacity = fromOpacity;
                await AnimateOpacityAsync(control, fromOpacity, to, ms, fadeToEasing).ConfigureAwait(true);
                break;
            }
            case "slideup":
            {
                // #to 0 (Anim modalSlideUp) → full page height; small widgets pass an explicit px.
                // MAUI PushModalAsync: opaque page slides over the page underneath (no fade).
                TryGetAnimDictString(rawSpec, "easing", out var slideUpEasing);
                var fullPage = Math.Abs(to) < 1;
                var fromOffset = fullPage ? ResolveSlideHeight(control) : Math.Abs(to);
                await AnimateSlideAsync(
                    control,
                    fromY: fromOffset,
                    toY: 0,
                    fromOpacity: fullPage ? 1 : 0,
                    toOpacity: 1,
                    ms,
                    slideUpEasing).ConfigureAwait(true);
                break;
            }
            case "slidedown":
            {
                // MAUI PopModalAsync: opaque page slides down; list stays visible underneath.
                TryGetAnimDictString(rawSpec, "easing", out var slideDownEasing);
                var fullPage = Math.Abs(to) < 1;
                var toOffset = fullPage ? ResolveSlideHeight(control) : Math.Abs(to);
                await AnimateSlideAsync(
                    control,
                    fromY: GetCurrentTranslateY(control),
                    toY: toOffset,
                    fromOpacity: fullPage ? 1 : control.Opacity,
                    toOpacity: fullPage ? 1 : 0,
                    ms,
                    slideDownEasing).ConfigureAwait(true);
                break;
            }
            case "slideinfromright":
            {
                // MAUI PushAsync — same host chrome slide as Flyout (320ms CubicEaseOut / Fluent).
                var width = ResolveSlideWidth(control, to);
                await PlayHostChromeSlideXAsync(control, fromX: width, toX: 0).ConfigureAwait(true);
                break;
            }
            case "slideinfromleft":
            {
                // MAUI PopAsync — same Flyout chrome curve; enter from the leading edge.
                var width = ResolveSlideWidth(control, to);
                await PlayHostChromeSlideXAsync(control, fromX: -Math.Abs(width) * 0.3, toX: 0)
                    .ConfigureAwait(true);
                break;
            }
            case "colorto":
            case "backgroundcolorto":
            case "textcolorto":
            {
                TryGetAnimDictString(rawSpec, "background", out var bgHex);
                TryGetAnimDictString(rawSpec, "foreground", out var fgHex);
                if (string.IsNullOrWhiteSpace(fgHex))
                    TryGetAnimDictString(rawSpec, "text", out fgHex);
                if (string.IsNullOrWhiteSpace(bgHex) && string.IsNullOrWhiteSpace(fgHex))
                    TryGetAnimDictString(rawSpec, "to", out bgHex);
                TryGetAnimDictString(rawSpec, "easing", out var easing);
                var rate = 16;
                if (TryGetAnimDictValue(rawSpec, "rate", out var rateRaw) && rateRaw is not null)
                    rate = Math.Max(1, Convert.ToInt32(rateRaw));
                await AnimateColorsAsync(control, bgHex, fgHex, ms, easing ?? "Linear", rate)
                    .ConfigureAwait(true);
                break;
            }
            case "rotateto":
            {
                TryGetAnimDictString(rawSpec, "easing", out var rotateEasing);
                var fromAngle = EnsureRotateTransform(control).Angle;
                if (TryGetAnimDictValue(rawSpec, "from", out var fromAngleRaw) && fromAngleRaw is not null)
                    fromAngle = Convert.ToDouble(fromAngleRaw);
                await AnimateRotationAsync(control, fromAngle, to, ms, rotateEasing)
                    .ConfigureAwait(true);
                break;
            }
            case "translateto":
            {
                TryGetAnimDictString(rawSpec, "easing", out var translateEasing);
                var tt = EnsureTranslateTransform(control);
                var toX = 0.0;
                var toY = to; // fallback: #to as Y when x/y omitted
                if (TryGetAnimDictValue(rawSpec, "x", out var xRaw) && xRaw is not null)
                    toX = Convert.ToDouble(xRaw);
                if (TryGetAnimDictValue(rawSpec, "y", out var yRaw) && yRaw is not null)
                    toY = Convert.ToDouble(yRaw);
                var fromX = tt.X;
                var fromY = tt.Y;
                if (TryGetAnimDictValue(rawSpec, "fromX", out var fromXRaw) && fromXRaw is not null)
                    fromX = Convert.ToDouble(fromXRaw);
                if (TryGetAnimDictValue(rawSpec, "fromY", out var fromYRaw) && fromYRaw is not null)
                    fromY = Convert.ToDouble(fromYRaw);
                await AnimateTranslateToAsync(control, fromX, fromY, toX, toY, ms, translateEasing)
                    .ConfigureAwait(true);
                break;
            }
            case "parallel":
            {
                var kids = ExtractAnimSpecList(rawSpec);
                if (kids.Count > 0)
                {
                    await Task.WhenAll(kids.Select(kid =>
                    {
                        if (!TryParseAnimationSpec(kid, out var kKind, out var kTo, out var kMs))
                            return Task.CompletedTask;
                        return PlayWidgetAnimationCoreAsync(control, kKind, kTo, kMs, kid);
                    })).ConfigureAwait(true);
                }
                break;
            }
            case "sequence":
            {
                foreach (var kid in ExtractAnimSpecList(rawSpec))
                {
                    if (!TryParseAnimationSpec(kid, out var kKind, out var kTo, out var kMs))
                        continue;
                    await PlayWidgetAnimationCoreAsync(control, kKind, kTo, kMs, kid)
                        .ConfigureAwait(true);
                }
                break;
            }
            case "vibrate":
            case "shake":
            {
                await AnimateVibrateAsync(control, ms).ConfigureAwait(true);
                break;
            }
        }
    }

    /// <summary>Horizontal + rotational vibration for <c>#vibrate</c> / <c>#shake</c>, then rest pose.</summary>
    private async Task AnimateVibrateAsync(Control control, int ms)
    {
        ms = Math.Max(1, ms);
        var previous = control.RenderTransform;
        var previousClip = control.ClipToBounds;
        var parent = control.Parent as Control;
        var parentClip = parent?.ClipToBounds ?? true;
        control.RenderTransformOrigin = new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
        var translate = new TranslateTransform();
        var rotate = new RotateTransform();
        var group = new TransformGroup();
        group.Children.Add(translate);
        group.Children.Add(rotate);
        control.RenderTransform = group;
        control.ClipToBounds = false;
        if (parent is not null)
            parent.ClipToBounds = false;
        _host.ClipToBounds = false;

        var started = DateTime.UtcNow;
        const double cycles = 18;
        try
        {
            while (!_isClosed)
            {
                var t = Math.Clamp((DateTime.UtcNow - started).TotalMilliseconds / ms, 0, 1);
                if (t >= 1)
                    break;
                var decay = 1 - t;
                var wave = Math.Sin(t * cycles * Math.PI * 2);
                translate.X = wave * 18 * decay;
                translate.Y = Math.Cos(t * cycles * Math.PI * 2) * 10 * decay;
                rotate.Angle = wave * 6 * decay;
                await Task.Delay(16).ConfigureAwait(true);
            }
        }
        finally
        {
            translate.X = 0;
            translate.Y = 0;
            rotate.Angle = 0;
            control.RenderTransform = previous;
            control.ClipToBounds = previousClip;
            if (parent is not null)
                parent.ClipToBounds = parentClip;
            _host.ClipToBounds = true;
        }
    }

    private static bool TryGetAnimDictValue(object? raw, string name, out object? value)
    {
        value = null;
        if (raw is not Dictionary<object, object?> dict) return false;
        foreach (var kv in dict)
        {
            var k = kv.Key is StSymbol s ? s.Name : kv.Key?.ToString();
            if (string.Equals(k, name, StringComparison.OrdinalIgnoreCase))
            {
                value = kv.Value;
                return true;
            }
        }
        return false;
    }

    private static bool TryGetAnimDictString(object? raw, string name, out string? value)
    {
        value = null;
        if (!TryGetAnimDictValue(raw, name, out var boxed) || boxed is null)
            return false;
        value = boxed is StSymbol sym ? sym.Name : boxed.ToString();
        return !string.IsNullOrWhiteSpace(value);
    }

    private async Task AnimateColorsAsync(
        Control control,
        string? backgroundHex,
        string? foregroundHex,
        int ms,
        string easingName,
        int rateMs)
    {
        Color? toBg = null;
        Color? toFg = null;
        if (!string.IsNullOrWhiteSpace(backgroundHex) &&
            ParseBrush(backgroundHex) is SolidColorBrush bgBrush)
            toBg = bgBrush.Color;
        if (!string.IsNullOrWhiteSpace(foregroundHex) &&
            ParseBrush(foregroundHex) is SolidColorBrush fgBrush)
            toFg = fgBrush.Color;

        if (toBg is null && toFg is null)
            return;

        var fromBg = GetControlBackgroundColor(control) ?? Colors.White;
        var textTargets = CollectForegroundTargets(control).ToList();
        var fromFg = textTargets.Count > 0
            ? (textTargets[0].GetValue(TextBlock.ForegroundProperty) as SolidColorBrush)?.Color
              ?? Colors.Black
            : Colors.Black;

        // Identical endpoints look like a "broken" second Animate — nudge the start so motion is visible.
        if (toBg is Color sameBg && ColorsNearlyEqual(fromBg, sameBg))
            fromBg = ContrastingSeed(sameBg);
        if (toFg is Color sameFg && ColorsNearlyEqual(fromFg, sameFg))
            fromFg = ContrastingSeed(sameFg);

        // MAUI Animate(name, …) replaces a running animation with the same name on that view.
        var generation = ColorAnimationGenerations.GetOrCreateValue(control);
        var myGeneration = ++generation.Value;

        await AnimateDoubleAsync(ms, rateMs, t =>
        {
            if (generation.Value != myGeneration)
                return;
            var eased = ApplyEasing(easingName, t);
            if (toBg is Color bgTarget)
                SetControlBackground(control, LerpColor(fromBg, bgTarget, eased));
            if (toFg is Color fgTarget)
            {
                var lerped = LerpColor(fromFg, fgTarget, eased);
                foreach (var tb in textTargets)
                    tb.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(lerped));
                if (control is TextBlock selfLabel)
                    selfLabel.Foreground = new SolidColorBrush(lerped);
            }
        }).ConfigureAwait(true);
    }

    private static readonly ConditionalWeakTable<Control, StrongBox<int>> ColorAnimationGenerations = new();

    private static bool ColorsNearlyEqual(Color a, Color b)
        => Math.Abs(a.R - b.R) < 3 && Math.Abs(a.G - b.G) < 3 && Math.Abs(a.B - b.B) < 3 && Math.Abs(a.A - b.A) < 3;

    private static Color ContrastingSeed(Color target)
        => Color.FromArgb(
            target.A,
            (byte)(255 - target.R),
            (byte)(255 - target.G),
            (byte)(255 - target.B));

    private static IEnumerable<TextBlock> CollectForegroundTargets(Control control)
    {
        if (control is TextBlock self)
            yield return self;

        if (control is Panel panel)
        {
            foreach (var child in panel.Children)
            {
                if (child is TextBlock tb)
                    yield return tb;
                else if (child is Control nested)
                {
                    foreach (var inner in CollectForegroundTargets(nested))
                        yield return inner;
                }
            }
        }
        else if (control is Decorator decorator && decorator.Child is Control decorated)
        {
            foreach (var inner in CollectForegroundTargets(decorated))
                yield return inner;
        }
        else if (control is ContentControl { Content: Control content })
        {
            foreach (var inner in CollectForegroundTargets(content))
                yield return inner;
        }
    }

    private static Color? GetControlBackgroundColor(Control control)
    {
        if (control is TextBox fieldBox)
        {
            if (TextFieldSurfacePins.TryGetValue(fieldBox, out var pin) && pin.Surface is SolidColorBrush pinned)
                return pinned.Color;
            return (fieldBox.Background as SolidColorBrush)?.Color;
        }
        if (control is Border { Background: SolidColorBrush borderBg })
            return borderBg.Color;
        if (control is Panel { Background: SolidColorBrush panelBg })
            return panelBg.Color;
        if (control is TextBlock { Background: SolidColorBrush labelBg })
            return labelBg.Color;
        return null;
    }

    private static void SetControlBackground(Control control, Color color)
    {
        var brush = new SolidColorBrush(color);
        switch (control)
        {
            case TextBox fieldBox:
                // HOST_PARITY: TextFieldColorToFluentResources — Trigger EnterActions/ExitActions
                // (FadeTriggerAction) tween the field fill; Fluent :focus paints from resources.
                PinTextFieldSurface(fieldBox, brush);
                fieldBox.Resources["TextControlBackground"] = brush;
                fieldBox.Resources["TextControlBackgroundPointerOver"] = brush;
                fieldBox.Resources["TextControlBackgroundFocused"] = brush;
                break;
            case Border border:
                border.Background = brush;
                break;
            case Panel panel:
                panel.Background = brush;
                break;
            case TextBlock label:
                label.Background = brush;
                break;
        }
    }

    private static Color LerpColor(Color from, Color to, double t)
    {
        t = Math.Clamp(t, 0, 1);
        byte Lerp(byte a, byte b) => (byte)Math.Round(a + (b - a) * t);
        return Color.FromArgb(Lerp(from.A, to.A), Lerp(from.R, to.R), Lerp(from.G, to.G), Lerp(from.B, to.B));
    }

    private static double ApplyEasing(string? name, double t)
    {
        t = Math.Clamp(t, 0, 1);
        var key = (name ?? "Linear").Trim().TrimStart('#').ToLowerInvariant();
        return key switch
        {
            "sinin" => 1 - Math.Cos(t * Math.PI / 2),
            "sinout" => Math.Sin(t * Math.PI / 2),
            "sininout" => -(Math.Cos(Math.PI * t) - 1) / 2,
            "cubicin" => t * t * t,
            "cubicout" => 1 - Math.Pow(1 - t, 3),
            "cubicinout" => t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2,
            "quadin" => t * t,
            "quadout" => 1 - (1 - t) * (1 - t),
            "quadinout" => t < 0.5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2,
            "quartin" => t * t * t * t,
            "quartout" => 1 - Math.Pow(1 - t, 4),
            "quartinout" => t < 0.5 ? 8 * t * t * t * t : 1 - Math.Pow(-2 * t + 2, 4) / 2,
            "quintin" => t * t * t * t * t,
            "quintout" => 1 - Math.Pow(1 - t, 5),
            "quintinout" => t < 0.5 ? 16 * t * t * t * t * t : 1 - Math.Pow(-2 * t + 2, 5) / 2,
            "expoin" => t == 0 ? 0 : Math.Pow(2, 10 * t - 10),
            "expoout" => t == 1 ? 1 : 1 - Math.Pow(2, -10 * t),
            "expoinout" => t == 0 ? 0 : t == 1 ? 1 : t < 0.5
                ? Math.Pow(2, 20 * t - 10) / 2
                : (2 - Math.Pow(2, -20 * t + 10)) / 2,
            "circin" => 1 - Math.Sqrt(1 - Math.Pow(t, 2)),
            "circout" => Math.Sqrt(1 - Math.Pow(t - 1, 2)),
            "circinout" => t < 0.5
                ? (1 - Math.Sqrt(1 - Math.Pow(2 * t, 2))) / 2
                : (Math.Sqrt(1 - Math.Pow(-2 * t + 2, 2)) + 1) / 2,
            "backin" => BackIn(t),
            "backout" => BackOut(t),
            "backinout" => t < 0.5
                ? (Math.Pow(2 * t, 2) * (3.5949095 * 2 * t - 2.5949095)) / 2
                : (Math.Pow(2 * t - 2, 2) * (3.5949095 * (t * 2 - 2) + 2.5949095) + 2) / 2,
            "bouncein" => 1 - BounceOut(1 - t),
            "bounceout" => BounceOut(t),
            "bounceinout" => t < 0.5
                ? (1 - BounceOut(1 - 2 * t)) / 2
                : (1 + BounceOut(2 * t - 1)) / 2,
            "elasticin" => t == 0 ? 0 : t == 1 ? 1 : -Math.Pow(2, 10 * t - 10) * Math.Sin((t * 10 - 10.75) * (2 * Math.PI) / 3),
            "elasticout" => t == 0 ? 0 : t == 1 ? 1 : Math.Pow(2, -10 * t) * Math.Sin((t * 10 - 0.75) * (2 * Math.PI) / 3) + 1,
            "elasticinout" => t == 0 ? 0 : t == 1 ? 1 : t < 0.5
                ? -(Math.Pow(2, 20 * t - 10) * Math.Sin((20 * t - 11.125) * (2 * Math.PI) / 4.5)) / 2
                : Math.Pow(2, -20 * t + 10) * Math.Sin((20 * t - 11.125) * (2 * Math.PI) / 4.5) / 2 + 1,
            // MAUI Easing.SpringIn / SpringOut == Penner Back (s=1.70158). Do not clamp —
            // intentional overshoot outside [0,1]; clamping caused choppy SpringOut plateaus.
            "springin" => BackIn(t),
            "springout" => BackOut(t),
            _ => t // Linear
        };
    }

    private static double BounceOut(double t)
    {
        if (t < 1 / 2.75) return 7.5625 * t * t;
        if (t < 2 / 2.75) { t -= 1.5 / 2.75; return 7.5625 * t * t + 0.75; }
        if (t < 2.5 / 2.75) { t -= 2.25 / 2.75; return 7.5625 * t * t + 0.9375; }
        t -= 2.625 / 2.75;
        return 7.5625 * t * t + 0.984375;
    }

    /// <summary>MAUI <c>Easing.SpringIn</c> / Penner BackIn (s = 1.70158).</summary>
    private static double BackIn(double t)
        => t * t * (2.70158 * t - 1.70158);

    /// <summary>MAUI <c>Easing.SpringOut</c> / Penner BackOut (s = 1.70158).</summary>
    private static double BackOut(double t)
        => 1 + 2.70158 * Math.Pow(t - 1, 3) + 1.70158 * Math.Pow(t - 1, 2);

    /// <summary>
    /// MAUI TouchBehavior press chrome: animate to PressedScale / PressedOpacity and hold.
    /// </summary>
    private async Task ApplyPressedVisualAsync(
        Control control,
        string kind,
        double to,
        int ms,
        double? pressedOpacity)
    {
        try
        {
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (_isClosed) return;
                control.RenderTransformOrigin =
                    new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
                var normalized = kind.TrimStart('#').ToLowerInvariant();
                var tasks = new List<Task>();
                if (normalized is "scalepulse" or "scaleto")
                    tasks.Add(AnimateScaleAsync(control, GetCurrentScale(control), to, ms));
                if (normalized is "fadepulse")
                    tasks.Add(AnimateOpacityAsync(control, control.Opacity, to, ms));
                else if (pressedOpacity is double opacity)
                    tasks.Add(AnimateOpacityAsync(control, control.Opacity, opacity, ms));
                if (tasks.Count > 0)
                    await Task.WhenAll(tasks).ConfigureAwait(true);
            }).ConfigureAwait(false);
        }
        catch
        {
            // Chrome only.
        }
    }

    /// <summary>Restore idle scale/opacity after a held TouchBehavior press.</summary>
    private async Task RestoreIdleVisualAsync(
        Control control,
        string kind,
        int ms,
        double idleOpacity)
    {
        try
        {
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (_isClosed) return;
                var normalized = kind.TrimStart('#').ToLowerInvariant();
                var tasks = new List<Task>();
                if (normalized is "scalepulse" or "scaleto" or "fadepulse")
                {
                    if (normalized is not "fadepulse")
                        tasks.Add(AnimateScaleAsync(control, GetCurrentScale(control), 1.0, ms));
                    tasks.Add(AnimateOpacityAsync(control, control.Opacity, idleOpacity, ms));
                }
                else if (Math.Abs(control.Opacity - idleOpacity) > 0.001)
                    tasks.Add(AnimateOpacityAsync(control, control.Opacity, idleOpacity, ms));
                if (tasks.Count > 0)
                    await Task.WhenAll(tasks).ConfigureAwait(true);
            }).ConfigureAwait(false);
        }
        catch
        {
            // Chrome only.
        }
    }

    private static double GetCurrentScale(Control control)
        => control.RenderTransform switch
        {
            ScaleTransform st => st.ScaleX,
            TransformGroup tg => tg.Children.OfType<ScaleTransform>().FirstOrDefault()?.ScaleX ?? 1.0,
            _ => 1.0
        };

    private static double GetCurrentTranslateY(Control control)
        => control.RenderTransform switch
        {
            TranslateTransform tt => tt.Y,
            TransformGroup tg => tg.Children.OfType<TranslateTransform>().FirstOrDefault()?.Y ?? 0.0,
            _ => 0.0
        };

    private static TransformGroup EnsureTransformGroup(Control control)
    {
        if (control.RenderTransform is TransformGroup existing)
            return existing;

        var group = new TransformGroup();
        switch (control.RenderTransform)
        {
            case ScaleTransform st:
                group.Children.Add(st);
                break;
            case TranslateTransform tt:
                group.Children.Add(tt);
                break;
            case Transform other:
                group.Children.Add(other);
                break;
        }

        control.RenderTransform = group;
        control.RenderTransformOrigin = new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
        return group;
    }

    private static ScaleTransform EnsureScaleTransform(Control control)
    {
        if (control.RenderTransform is ScaleTransform existing)
            return existing;

        var group = EnsureTransformGroup(control);
        var scale = group.Children.OfType<ScaleTransform>().FirstOrDefault();
        if (scale is not null)
            return scale;

        scale = new ScaleTransform(1, 1);
        group.Children.Insert(0, scale);
        return scale;
    }

    private static RotateTransform EnsureRotateTransform(Control control)
    {
        if (control.RenderTransform is RotateTransform existing)
            return existing;

        var group = EnsureTransformGroup(control);
        var rotate = group.Children.OfType<RotateTransform>().FirstOrDefault();
        if (rotate is not null)
            return rotate;

        rotate = new RotateTransform(0);
        group.Children.Add(rotate);
        return rotate;
    }

    private static TranslateTransform EnsureTranslateTransform(Control control)
    {
        if (control.RenderTransform is TranslateTransform existing)
            return existing;

        var group = EnsureTransformGroup(control);
        var translate = group.Children.OfType<TranslateTransform>().FirstOrDefault();
        if (translate is not null)
            return translate;

        translate = new TranslateTransform(0, 0);
        group.Children.Add(translate);
        return translate;
    }

    private static List<object> ExtractAnimSpecList(object? rawSpec)
    {
        var list = new List<object>();
        if (!TryGetAnimDictValue(rawSpec, "anims", out var boxed) || boxed is null)
            return list;
        // ST #( … ) is List<object> / List<object?>; prefer non-generic IEnumerable so both match.
        if (boxed is string)
            return list;
        if (boxed is System.Collections.IEnumerable plain)
        {
            foreach (var item in plain)
            {
                if (item is null || item is false || item is true || item is string || item is char)
                    continue;
                if (item is Dictionary<object, object?> || item is System.Collections.IDictionary)
                    list.Add(item);
            }
        }
        return list;
    }

    private static async Task AnimateRotationAsync(
        Control control,
        double from,
        double to,
        int ms,
        string? easingName = null)
    {
        var rt = EnsureRotateTransform(control);
        await AnimateDoubleAsync(ms, t =>
        {
            var eased = ApplyEasing(easingName, t);
            rt.Angle = from + (to - from) * eased;
        }).ConfigureAwait(true);
    }

    private static async Task AnimateTranslateToAsync(
        Control control,
        double fromX,
        double fromY,
        double toX,
        double toY,
        int ms,
        string? easingName = null)
    {
        var tt = EnsureTranslateTransform(control);
        await AnimateDoubleAsync(ms, t =>
        {
            var eased = ApplyEasing(easingName, t);
            tt.X = fromX + (toX - fromX) * eased;
            tt.Y = fromY + (toY - fromY) * eased;
        }).ConfigureAwait(true);
    }

    private static async Task AnimateScaleAsync(
        Control control,
        double from,
        double to,
        int ms,
        string? easingName = null)
    {
        var st = EnsureScaleTransform(control);
        await AnimateDoubleAsync(ms, t =>
        {
            var eased = ApplyEasing(easingName, t);
            var v = from + (to - from) * eased;
            st.ScaleX = v;
            st.ScaleY = v;
        }).ConfigureAwait(true);
    }

    private static async Task AnimateOpacityAsync(
        Control control,
        double from,
        double to,
        int ms,
        string? easingName = null)
    {
        await AnimateDoubleAsync(ms, t =>
        {
            var eased = ApplyEasing(easingName, t);
            control.Opacity = from + (to - from) * eased;
        }).ConfigureAwait(true);
    }

    private static async Task AnimateSlideAsync(
        Control control,
        double fromY,
        double toY,
        double fromOpacity,
        double toOpacity,
        int ms,
        string? easingName = null)
    {
        var tt = EnsureTranslateTransform(control);
        // Snap to the off-screen / start pose before the first paint of the tween (MAUI modal).
        tt.Y = fromY;
        control.Opacity = fromOpacity;
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
        await AnimateDoubleAsync(ms, t =>
        {
            var eased = ApplyEasing(easingName, t);
            tt.Y = fromY + (toY - fromY) * eased;
            control.Opacity = fromOpacity + (toOpacity - fromOpacity) * eased;
        }).ConfigureAwait(true);
    }

    /// <summary>
    /// Same property transition Fluent uses under SplitView (Flyout): DoubleTransition on
    /// TranslateTransform.X for <see cref="HostChromeSlideDuration"/> with
    /// <see cref="HostChromeSlideEasing"/>. NavigationPage push/pop call this — one chrome curve.
    /// </summary>
    private static async Task PlayHostChromeSlideXAsync(Control control, double fromX, double toX)
    {
        var tt = EnsureTranslateTransform(control);
        control.Opacity = 1;
        // Snap without a transition so the off-screen pose is not itself animated.
        tt.Transitions = null;
        tt.X = fromX;
        tt.Y = 0;
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);

        tt.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = TranslateTransform.XProperty,
                Duration = HostChromeSlideDuration,
                Easing = HostChromeSlideEasing
            }
        };
        tt.X = toX;
        await Task.Delay(HostChromeSlideDuration);
        if (tt.Transitions is not null)
            tt.Transitions = null;
        tt.X = toX;
    }

    /// <summary>
    /// IndicatorView dot tap → carousel page: scrub <see cref="ScrollViewer.Offset"/> on
    /// animation frames like a swipe (Transitions on Offset do not drive the presenter).
    /// </summary>
    private async Task AnimateCarouselOffsetAsync(
        ScrollViewer sv, CarouselPagerState state, CancellationTokenSource cts, Vector target)
    {
        var from = sv.Offset;
        var distance = Math.Abs(target.X - from.X) + Math.Abs(target.Y - from.Y);
        var durationMs = (int)Math.Clamp(
            distance / CarouselSwipePixelsPerMs,
            CarouselSwipeMinMs,
            CarouselSwipeMaxMs);
        var top = TopLevel.GetTopLevel(sv);
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sw = System.Diagnostics.Stopwatch.StartNew();

        void Frame(TimeSpan _)
        {
            if (_isClosed || cts.IsCancellationRequested)
            {
                tcs.TrySetResult();
                return;
            }

            var t = Math.Clamp(sw.Elapsed.TotalMilliseconds / durationMs, 0, 1);
            var eased = HostChromeSlideEasing.Ease(t);
            sv.Offset = new Vector(
                from.X + (target.X - from.X) * eased,
                from.Y + (target.Y - from.Y) * eased);

            if (t >= 1)
            {
                sv.Offset = target;
                tcs.TrySetResult();
                return;
            }

            if (top is not null)
                top.RequestAnimationFrame(Frame);
            else
                tcs.TrySetResult();
        }

        try
        {
            if (top is null || durationMs <= 0 || distance < 0.5)
            {
                sv.Offset = target;
                return;
            }

            using (cts.Token.Register(() => tcs.TrySetResult()))
            {
                top.RequestAnimationFrame(Frame);
                await tcs.Task.ConfigureAwait(true);
            }

            if (!_isClosed && !cts.IsCancellationRequested)
                sv.Offset = target;
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (ReferenceEquals(state.SnapCts, cts))
            {
                state.SnapCts.Dispose();
                state.SnapCts = null;
                state.AnimatingTo = null;
            }
        }
    }

    /// <summary>
    /// After layout, keep an in-flight swipe. A rebuilt pager restores the previous
    /// Offset and animates to the new page instead of hard-snapping.
    /// </summary>
    private static void SnapCarouselAfterLayout(
        ScrollViewer sv, CarouselPagerState state, Action<int, bool> snapTo)
    {
        if (state.SnapCts is not null)
            return;
        if (state.HoldCarry is Vector carry)
        {
            sv.Offset = carry;
            state.HoldCarry = null;
            snapTo(state.ModelPosition, true);
            return;
        }
        snapTo(state.ModelPosition, false);
    }

    private static double ResolveSlideWidth(Control control, double toHint)
    {
        if (control.Bounds.Width > 1)
            return control.Bounds.Width;
        if (Math.Abs(toHint) > 1)
            return Math.Abs(toHint);
        return 400;
    }

    /// <summary>PushModalAsync / PopModalAsync full-page Y slide when Anim uses <c>#to -> 0</c>.</summary>
    private static double ResolveSlideHeight(Control control)
    {
        if (control.Bounds.Height > 1)
            return control.Bounds.Height;
        var top = TopLevel.GetTopLevel(control);
        if (top is not null && top.Bounds.Height > 1)
            return top.Bounds.Height;
        return 720;
    }

    private static Task AnimateDoubleAsync(int ms, Action<double> apply)
        => AnimateDoubleAsync(ms, rateMs: 8, apply);

    /// <summary>
    /// UI-thread tween for scale/fade pulses. Page / Flyout slides use
    /// <see cref="PlayHostChromeSlideXAsync"/> (Fluent DoubleTransition).
    /// </summary>
    private static async Task AnimateDoubleAsync(int ms, int rateMs, Action<double> apply)
    {
        if (ms <= 0)
        {
            apply(1);
            return;
        }

        var frame = Math.Max(1, rateMs);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            var t = Math.Clamp(sw.ElapsedMilliseconds / (double)ms, 0, 1);
            apply(t);
            await Task.Delay(frame).ConfigureAwait(true);
        }
        apply(1);
    }

    private static object? GetProp(StWidgetNode node, string key)
    {
        object? raw = null;
        if (!node.Props.TryGetValue(key, out raw))
        {
            foreach (var kv in node.Props)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    raw = kv.Value;
                    break;
                }
            }
        }
        return OnIdiomResolver.ResolveValue(raw, St2Native.Core.Interpreter.ScreenMetrics.IsPhone);
    }

    /// <summary>
    /// Overlay z-stack layer alignment. <c>alignment: #center</c> stays content-sized
    /// (BugSweeper ribbons / Play again); other layers stretch to fill the cell.
    /// </summary>
    /// <summary>
    /// Retained AbsoluteLayout host: Avalonia <see cref="Canvas"/> plus child nodes for bounds.
    /// </summary>
    private sealed class AbsoluteLayoutSurface(Canvas canvas)
    {
        public Canvas Canvas { get; } = canvas;
        public List<(Control Control, StWidgetNode Node)> Entries { get; } = new();
    }

    private static void LayoutAbsoluteLayoutSurface(Grid host, AbsoluteLayoutSurface surface)
    {
        var pw = host.Bounds.Width;
        var ph = host.Bounds.Height;
        if (pw <= 0 || ph <= 0) return;
        if (Math.Abs(surface.Canvas.Width - pw) > 0.5)
            surface.Canvas.Width = pw;
        if (Math.Abs(surface.Canvas.Height - ph) > 0.5)
            surface.Canvas.Height = ph;
        foreach (var (child, childNode) in surface.Entries)
        {
            child.Measure(Size.Infinity);
            var cw = child.DesiredSize.Width;
            var ch = child.DesiredSize.Height;
            ParseAbsoluteLayoutBounds(
                childNode,
                out var bx, out var by, out var bw, out var bh,
                out var proportional);
            if (bw > 0) { child.Width = proportional ? bw * pw : bw; cw = child.Width; }
            if (bh > 0) { child.Height = proportional ? bh * ph : bh; ch = child.Height; }
            var left = proportional ? bx * Math.Max(0, pw - cw) : bx;
            var top = proportional ? by * Math.Max(0, ph - ch) : by;
            Canvas.SetLeft(child, left);
            Canvas.SetTop(child, top);
        }
    }

    /// <summary>
    /// MAUI AbsoluteLayout.LayoutBounds + LayoutFlags=PositionProportional.
    /// Bounds: <c>x,y</c> or <c>x,y,w,h</c>. Auto size when w/h omitted or negative.
    /// </summary>
    private static void ParseAbsoluteLayoutBounds(
        StWidgetNode node,
        out double x, out double y, out double w, out double h,
        out bool positionProportional)
    {
        x = 0; y = 0; w = -1; h = -1;
        var flagsRaw = PropAsString(
            GetProp(node, "layoutFlags") ?? GetProp(node, "LayoutFlags") ?? "") ?? "";
        positionProportional = flagsRaw.Contains("PositionProportional", StringComparison.OrdinalIgnoreCase)
            || flagsRaw.Contains("positionProportional", StringComparison.OrdinalIgnoreCase)
            || flagsRaw.TrimStart('#').Equals("positionProportional", StringComparison.OrdinalIgnoreCase);

        var boundsRaw = PropAsString(
            GetProp(node, "layoutBounds") ?? GetProp(node, "LayoutBounds") ?? "") ?? "";
        if (string.IsNullOrWhiteSpace(boundsRaw))
            return;

        var parts = boundsRaw.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2
            && TryParseAbsoluteCoord(parts[0], out x)
            && TryParseAbsoluteCoord(parts[1], out y))
        {
            if (parts.Length >= 4)
            {
                if (TryParseAbsoluteCoord(parts[2], out var pw)) w = pw;
                if (TryParseAbsoluteCoord(parts[3], out var ph)) h = ph;
            }
            // Defensive: unit-interval x/y without flags still means MAUI PositionProportional
            // (ControlGallery bounce uses '0,0' / '1,0' style pairs).
            if (!positionProportional && x is >= 0 and <= 1 && y is >= 0 and <= 1)
                positionProportional = true;
        }
    }

    private static bool TryParseAbsoluteCoord(string raw, out double value)
    {
        value = -1;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (raw.Equals("AutoSize", StringComparison.OrdinalIgnoreCase) ||
            raw.Equals("-1", StringComparison.Ordinal))
            return false;
        return double.TryParse(raw, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    private static void ApplyOverlayLayerAlignment(
        Control layer,
        StWidgetNode node,
        bool hasSizedOverlay,
        string alignRaw,
        string valignRaw)
    {
        var align = (alignRaw ?? "").Trim().TrimStart('#').ToLowerInvariant();
        var valign = (valignRaw ?? "").Trim().TrimStart('#').ToLowerInvariant();

        if (align is "center" or "middle")
        {
            layer.HorizontalAlignment = HorizontalAlignment.Center;
            layer.VerticalAlignment = valign switch
            {
                "top" or "start" => VerticalAlignment.Top,
                "bottom" or "end" => VerticalAlignment.Bottom,
                _ => VerticalAlignment.Center
            };
            return;
        }

        if (hasSizedOverlay)
        {
            layer.HorizontalAlignment = align switch
            {
                "end" or "trailing" or "right" => HorizontalAlignment.Right,
                "start" or "leading" or "left" => HorizontalAlignment.Left,
                "stretch" or "fill" => HorizontalAlignment.Stretch,
                _ => ResolveHorizontalAlignment(node, HorizontalAlignment.Stretch)
            };
            layer.VerticalAlignment = valign switch
            {
                "top" or "start" => VerticalAlignment.Top,
                "bottom" or "end" => VerticalAlignment.Bottom,
                "center" or "middle" => VerticalAlignment.Center,
                _ => VerticalAlignment.Stretch
            };
            return;
        }

        layer.HorizontalAlignment = align switch
        {
            "end" or "trailing" or "right" => HorizontalAlignment.Right,
            "start" or "leading" or "left" => HorizontalAlignment.Left,
            _ => HorizontalAlignment.Stretch
        };
        layer.VerticalAlignment = valign switch
        {
            "top" or "start" => VerticalAlignment.Top,
            "bottom" or "end" => VerticalAlignment.Bottom,
            "center" or "middle" => VerticalAlignment.Center,
            _ => VerticalAlignment.Stretch
        };
    }

    private static bool TryGetVisibleProp(StWidgetNode node, out bool isVisible)
    {
        isVisible = true;
        var raw = GetProp(node, "visible");
        if (raw is null) return false;
        if (raw is bool b)
        {
            isVisible = b;
            return true;
        }
        if (Equals(raw, false))
        {
            isVisible = false;
            return true;
        }
        if (Equals(raw, true))
        {
            isVisible = true;
            return true;
        }
        var text = PropAsString(raw)?.Trim();
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (bool.TryParse(text, out var parsed))
        {
            isVisible = parsed;
            return true;
        }
        if (text.Equals("false", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("no", StringComparison.OrdinalIgnoreCase) ||
            text == "0")
        {
            isVisible = false;
            return true;
        }
        if (text.Equals("true", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("yes", StringComparison.OrdinalIgnoreCase) ||
            text == "1")
        {
            isVisible = true;
            return true;
        }
        return false;
    }

    private static bool HasFlag(StWidgetNode node, string key)
    {
        var val = GetProp(node, key);
        return val is true || (val is not null && !Equals(val, false));
    }

    /// <summary>Label wrap: defaults to true. wrap: false sizes the text to one line (MAUI Label in a shrink-wrapped Popup).</summary>
    /// <summary>
    /// Vertical page wash (MAUI LinearGradientBrush StartPoint 0,0 → EndPoint 0,1).
    /// Card fills stay on <see cref="ParseCardBackgroundBrush"/> so diagonal hero brushes are unchanged.
    /// </summary>
    private IBrush? ParseVerticalBrush(StWidgetNode node)
    {
        var start = PropAsString(GetProp(node, "backgroundBrushStart") ?? GetProp(node, "fillStart"));
        var end = PropAsString(GetProp(node, "backgroundBrushEnd") ?? GetProp(node, "fillEnd"));
        if (string.IsNullOrWhiteSpace(start) || string.IsNullOrWhiteSpace(end))
            return null;
        if (ParseBrush(start) is not SolidColorBrush startBrush ||
            ParseBrush(end) is not SolidColorBrush endBrush)
            return null;
        return new LinearGradientBrush
        {
            StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
            EndPoint = new Avalonia.RelativePoint(0, 1, Avalonia.RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(startBrush.Color, 0),
                new GradientStop(endBrush.Color, 1)
            }
        };
    }

    private static void ApplyRotation(Control control, StWidgetNode node)
    {
        if (!TryGetDoubleProp(node, "rotation", out var degrees) || Math.Abs(degrees) <= 0.01)
            return;
        control.RenderTransformOrigin = new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
        control.RenderTransform = new RotateTransform(degrees);
    }

    /// <summary>
    /// MAUI Rotation / Scale on labels and other views.
    /// HOST_PARITY: WidgetRotationScale
    /// Image rotation stays on the image visual so this pass does not rotate twice.
    /// animationKey widgets keep the host animation transform.
    /// </summary>
    private static void ApplyWidgetTransform(Control control, StWidgetNode node)
    {
        if (string.Equals(node.Kind, "Image", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(node.Kind, "ImageButton", StringComparison.OrdinalIgnoreCase))
            return;
        if (GetProp(node, "animationKey") is not null)
            return;

        var hasRotation = TryGetDoubleProp(node, "rotation", out var degrees);
        var hasScale = TryGetDoubleProp(node, "scale", out var scale);
        if (!hasRotation && !hasScale)
            return;
        if (hasRotation && Math.Abs(degrees) <= 0.01 && (!hasScale || Math.Abs(scale - 1.0) <= 0.001))
            return;
        if (!hasRotation && Math.Abs(scale - 1.0) <= 0.001)
            return;

        var group = new TransformGroup();
        if (hasScale)
            group.Children.Add(new ScaleTransform(scale, scale));
        if (hasRotation)
            group.Children.Add(new RotateTransform(degrees));
        control.RenderTransformOrigin = new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
        control.RenderTransform = group;
    }

    /// <summary>
    /// Continuous 360° spin for Spinner / ActivityIndicator. Uses a DispatcherTimer
    /// (same pattern as rotateCycle:). Prefer an asymmetric glyph/path — a near-full
    /// ellipse looks static when rotated.
    /// </summary>
    private static void StartIndeterminateSpin(Control control)
    {
        var rotate = new RotateTransform(0);
        control.RenderTransformOrigin = new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
        control.RenderTransform = rotate;
        // ~1s per revolution; 15° steps stay readable at 60ms.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        void Start()
        {
            if (!timer.IsEnabled)
                timer.Start();
        }
        timer.Tick += (_, _) =>
        {
            rotate.Angle = (rotate.Angle + 15) % 360;
            control.InvalidateVisual();
        };
        control.AttachedToVisualTree += (_, _) => Start();
        control.DetachedFromVisualTree += (_, _) =>
        {
            timer.Stop();
            Dispatcher.UIThread.Post(() =>
            {
                if (control.IsAttachedToVisualTree())
                    Start();
            }, DispatcherPriority.Background);
        };
        if (control.IsAttachedToVisualTree())
            Start();
    }

    /// <summary>
    /// Step this control through rotateCycle: on a local timer. Does not dispatch, so the page is not rebuilt.
    /// </summary>
    private static void StartRotateCycle(Control control, StWidgetNode node)
    {
        if (GetProp(node, "rotateCycle") is not System.Collections.IEnumerable raw || raw is string)
            return;
        var degrees = new List<double>();
        foreach (var item in raw)
        {
            if (item is null) continue;
            try
            {
                degrees.Add(Convert.ToDouble(item, System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (FormatException)
            {
            }
            catch (InvalidCastException)
            {
            }
        }
        if (degrees.Count == 0) return;
        var ms = 300.0;
        if (TryGetDoubleProp(node, "rotateEvery", out var every) && every >= 50)
            ms = every;
        var index = 0;
        var rotate = new RotateTransform(degrees[0]);
        control.RenderTransformOrigin = new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
        control.RenderTransform = rotate;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) =>
        {
            index = (index + 1) % degrees.Count;
            rotate.Angle = degrees[index];
        };
        // Reparenting during the first layout detaches the control once. Stop only while it
        // is actually out of the tree, and start again when it comes back.
        control.AttachedToVisualTree += (_, _) =>
        {
            if (!timer.IsEnabled)
                timer.Start();
        };
        control.DetachedFromVisualTree += (_, _) =>
        {
            timer.Stop();
            Dispatcher.UIThread.Post(() =>
            {
                if (control.IsAttachedToVisualTree())
                    timer.Start();
            }, DispatcherPriority.Background);
        };
        timer.Start();
    }

    private static void ApplyPlaceholderColor(TextBox box, IBrush brush)
    {
        // Watermark is a template TextBlock; do not use Nesting() (that throws and aborts MVU).
        box.Styles.Add(new Style(x => x.OfType<TextBlock>().Name("PART_Watermark"))
        {
            Setters = { new Setter(TextBlock.ForegroundProperty, brush) }
        });
    }

    /// <summary>
    /// MAUI SearchBar chrome: rounded fill, leading magnifier, and a trailing Clear (×) when text is present.
    /// Icons are sibling columns, not layers over the TextBox, so clicks and the caret reach the editor.
    /// HOST_PARITY: SearchBarClearButton
    /// </summary>
    private static Control WrapSearchChrome(TextBox tb, IBrush iconBrush)
    {
        if (tb.CornerRadius.TopLeft < 1)
            tb.CornerRadius = new Avalonia.CornerRadius(10);
        var fill = tb.Background ?? Brushes.Transparent;
        var radius = tb.CornerRadius;
        var shellBorderBrush = tb.BorderBrush ?? Brushes.Transparent;
        var shellBorderThickness = tb.BorderThickness;
        // The rounded shell owns the fill and border. A transparent editor still hit-tests across its column.
        PinTextFieldSurface(tb, Brushes.Transparent);
        tb.CornerRadius = new Avalonia.CornerRadius(0);
        tb.BorderBrush = Brushes.Transparent;
        tb.BorderThickness = new Avalonia.Thickness(0);
        tb.MinHeight = Math.Max(36, tb.MinHeight);
        tb.HorizontalAlignment = HorizontalAlignment.Stretch;
        tb.VerticalAlignment = VerticalAlignment.Stretch;
        var icon = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M9.5,3.5 a4.5,4.5 0 1 1 0,9 a4.5,4.5 0 1 1 0,-9 M12.8,12.2 L16.5,16"),
            Stroke = iconBrush,
            StrokeThickness = 1.5,
            StrokeJoin = PenLineJoin.Round,
            StrokeLineCap = PenLineCap.Round,
            Width = 14,
            Height = 14,
            Stretch = Stretch.None,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        var gutter = new Border
        {
            Width = 28,
            Background = Brushes.Transparent,
            IsHitTestVisible = false,
            Child = icon,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var clearGlyph = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M5,5 L13,13 M13,5 L5,13"),
            Stroke = iconBrush,
            StrokeThickness = 1.6,
            StrokeLineCap = PenLineCap.Round,
            Width = 14,
            Height = 14,
            Stretch = Stretch.None,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        var clearHit = new Border
        {
            Width = 32,
            Background = Brushes.Transparent,
            Child = clearGlyph,
            VerticalAlignment = VerticalAlignment.Stretch,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            IsVisible = !string.IsNullOrEmpty(tb.Text)
        };
        clearHit.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(clearHit).Properties.IsLeftButtonPressed)
                return;
            e.Handled = true;
            tb.Text = "";
            clearHit.IsVisible = false;
            tb.Focus();
        };
        tb.TextChanged += (_, _) =>
        {
            clearHit.IsVisible = !string.IsNullOrEmpty(tb.Text);
        };
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        Grid.SetColumn(gutter, 0);
        Grid.SetColumn(tb, 1);
        Grid.SetColumn(clearHit, 2);
        grid.Children.Add(gutter);
        grid.Children.Add(tb);
        grid.Children.Add(clearHit);
        var shell = new Border
        {
            Background = fill,
            BorderBrush = shellBorderBrush,
            BorderThickness = shellBorderThickness,
            CornerRadius = radius,
            Child = grid,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinHeight = 36
        };
        shell.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(shell).Properties.IsLeftButtonPressed && !tb.IsFocused)
                tb.Focus();
        };
        return shell;
    }

    private static bool TryParseDashArray(object? raw, out double[] dashes)
    {
        dashes = Array.Empty<double>();
        var text = raw is StSymbol sym ? sym.Name : raw?.ToString();
        if (string.IsNullOrWhiteSpace(text))
            return false;
        text = text.Trim().Trim('\'', '"');
        var parts = text.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var list = new List<double>();
        foreach (var part in parts)
        {
            if (double.TryParse(part, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var value) && value >= 0)
                list.Add(value);
        }
        if (list.Count == 0)
            return false;
        dashes = list.ToArray();
        return true;
    }

    private static Control BuildDashedStroke(IBrush stroke, double thickness, double radius, double[] dashes)
    {
        var scaled = new Avalonia.Collections.AvaloniaList<double>();
        var unit = thickness > 0.01 ? thickness : 1;
        foreach (var dash in dashes)
            scaled.Add(dash / unit);
        return new Avalonia.Controls.Shapes.Rectangle
        {
            Stroke = stroke,
            StrokeThickness = thickness,
            StrokeDashArray = scaled,
            RadiusX = radius,
            RadiusY = radius,
            Fill = Brushes.Transparent,
            Margin = new Avalonia.Thickness(thickness / 2),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            IsHitTestVisible = false
        };
    }

    private static bool LabelWraps(StWidgetNode node)
    {
        var raw = GetProp(node, "wrap");
        if (raw is null) return true;
        if (raw is bool b) return b;
        var text = PropAsString(raw);
        if (string.IsNullOrWhiteSpace(text)) return true;
        return !text.Equals("false", StringComparison.OrdinalIgnoreCase)
               && !text.Equals("0", StringComparison.OrdinalIgnoreCase)
               && !text.Equals("no", StringComparison.OrdinalIgnoreCase);
    }

    private static double GetDoubleProp(StWidgetNode node, string key, double fallback)
        => TryGetDoubleProp(node, key, out var value) ? value : fallback;

    private static bool TryGetDoubleProp(StWidgetNode node, string key, out double value)
    {
        var raw = GetProp(node, key);
        if (raw is null)
        {
            value = 0;
            return false;
        }

        if (raw is double or float or int or long or decimal)
        {
            value = Convert.ToDouble(raw, System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        // Reject multi-value strings ("40,0,0,40", "20,10") — Convert.ToDouble would
        // treat commas as thousands separators (en-US: "40,0,0,40" → 400040 → capsule).
        var s = raw is StSymbol sym ? sym.Name : raw.ToString() ?? "";
        s = s.Trim().Trim('\'', '"');
        if (string.IsNullOrWhiteSpace(s) || s.IndexOfAny([',', ' ']) >= 0)
        {
            value = 0;
            return false;
        }

        if (double.TryParse(s, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out value))
            return true;

        value = 0;
        return false;
    }

    /// <summary>MAUI Thickness: a number, "h,v", or "l,t,r,b".</summary>
    private static bool TryParseThickness(object? raw, out Avalonia.Thickness thickness)
    {
        thickness = default;
        if (raw is null) return false;
        if (raw is bool) return false;
        try
        {
            if (raw is not string)
            {
                thickness = new Avalonia.Thickness(Convert.ToDouble(raw));
                return true;
            }
        }
        catch
        {
            return false;
        }

        var parts = raw.ToString()!.Split(new[] { ',', ' ' },
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        double P(string s) => double.Parse(s, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture);
        try
        {
            thickness = parts.Length switch
            {
                1 => new Avalonia.Thickness(P(parts[0])),
                2 => new Avalonia.Thickness(P(parts[0]), P(parts[1])),
                4 => new Avalonia.Thickness(P(parts[0]), P(parts[1]), P(parts[2]), P(parts[3])),
                _ => default
            };
            return parts.Length is 1 or 2 or 4;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// MAUI <c>Picker</c> → Avalonia <see cref="ComboBox"/> dropdown.
    /// </summary>
    private Control BuildPickerControl(StWidgetNode node)
    {
        // HOST_PARITY: PickerControl
        var items = new List<string>();
        // Accept List<object?>, ArrayList, and other IEnumerable (literal #('Aqua' …) arrays).
        var itemsRaw = GetProp(node, "items");
        if (itemsRaw is System.Collections.IEnumerable rawItems && itemsRaw is not string)
        {
            foreach (var item in rawItems)
            {
                var label = item?.ToString() ?? "";
                if (!string.IsNullOrEmpty(label))
                    items.Add(label);
            }
        }

        var selected = GetProp(node, "selectedItem")?.ToString() ?? "";
        var title = PropAsString(GetProp(node, "title") ?? GetProp(node, "placeholder")) ?? "";
        var combo = new ComboBox
        {
            ItemsSource = items,
            HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Stretch),
            MinHeight = 40,
            MinWidth = 180,
            Margin = new Avalonia.Thickness(0, 4),
            // MAUI Picker.Title — shown until a color is chosen.
            PlaceholderText = !string.IsNullOrWhiteSpace(title)
                ? title
                : (items.Count == 0 ? "Select…" : null)
        };
        if (!string.IsNullOrEmpty(selected))
        {
            var idx = items.FindIndex(i => string.Equals(i, selected, StringComparison.Ordinal));
            if (idx >= 0)
                combo.SelectedIndex = idx;
        }

        if (GetProp(node, "onSelect") is StBlock selectBlock)
        {
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedItem is not string pick) return;
                if (string.Equals(pick, selected, StringComparison.Ordinal)) return;
                selected = pick;
                EnqueueMvuWork(() => selectBlock.Value(pick));
            };
        }

        return combo;
    }

    /// <summary>
    /// MAUI <c>DatePicker</c> → composed date field + calendar popup.
    /// Avalonia <c>CalendarDatePicker</c> collapses to a stub under Live StackPanel layout;
    /// this chrome matches the toolkit sample (readable date + dropdown calendar).
    /// <c>value:</c> / onChange: use <c>yyyy-MM-dd</c> strings.
    /// </summary>
    private Control BuildTimePickerControl(StWidgetNode node)
    {
        // HOST_PARITY: TimePickerNativeDialog
        var raw = PropAsString(GetProp(node, "value")) ?? PropAsString(GetProp(node, "time")) ?? "9:00:00 AM";
        var fmt = PropAsString(GetProp(node, "format"))?.Trim() ?? "";
        var enUs = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        var initialSpan = TryParseTimeSpan(raw, out var ts) ? ts : new TimeSpan(9, 0, 0);
        var tp = new Avalonia.Controls.TimePicker
        {
            SelectedTime = initialSpan,
            HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Stretch),
            MinHeight = 40,
            Margin = new Avalonia.Thickness(0, 4)
        };
        if (GetProp(node, "onChange") is StBlock changeBlock)
        {
            tp.SelectedTimeChanged += (_, e) =>
            {
                if (e.NewTime is not { } next) return;
                var dt = DateTime.Today.Add(next);
                var formatted = dt.ToString(string.IsNullOrEmpty(fmt) ? "t" : fmt, enUs);
                EnqueueMvuWork(() => changeBlock.Value(formatted));
            };
        }
        return tp;
    }

    private static bool TryParseTimeSpan(string raw, out TimeSpan result)
    {
        result = new TimeSpan(9, 0, 0);
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var enUs = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        if (DateTime.TryParse(raw.Trim(), enUs, System.Globalization.DateTimeStyles.None, out var dt))
        {
            result = dt.TimeOfDay;
            return true;
        }
        return TimeSpan.TryParse(raw.Trim(), System.Globalization.CultureInfo.InvariantCulture, out result);
    }

    private Control BuildDatePickerControl(StWidgetNode node)
    {
        // HOST_PARITY: DatePickerNativeDialog
        var raw = PropAsString(GetProp(node, "value")) ?? PropAsString(GetProp(node, "date")) ?? "";
        var fmt = PropAsString(GetProp(node, "format"))?.Trim() ?? "";
        var displayFmt = string.IsNullOrEmpty(fmt) ? "M/d/yyyy" : fmt;
        DateTime? selected = TryParseDateOnly(raw, out var parsed) ? parsed.Date : null;
        var enUs = System.Globalization.CultureInfo.GetCultureInfo("en-US");

        var display = new TextBlock
        {
            Text = selected is { } d ? d.ToString(displayFmt, enUs) : "",
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.Parse("#1C1C1E")),
            TextWrapping = TextWrapping.NoWrap
        };

        var calendarIcon = new TextBlock
        {
            Text = "▾",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse("#3A3A3C")),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Avalonia.Thickness(8, 0, 0, 0)
        };
        DockPanel.SetDock(calendarIcon, Dock.Right);

        var row = new DockPanel { LastChildFill = true };
        row.Children.Add(calendarIcon);
        row.Children.Add(display);

        var calendar = new Calendar
        {
            SelectionMode = CalendarSelectionMode.SingleDate,
            Width = 280,
            Height = 300
        };
        if (selected is { } sel)
        {
            calendar.SelectedDate = sel;
            calendar.DisplayDate = sel;
        }

        var popup = new Popup
        {
            Placement = PlacementMode.Bottom,
            IsLightDismissEnabled = true,
            Child = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#C6C6C8")),
                BorderThickness = new Avalonia.Thickness(1),
                CornerRadius = new Avalonia.CornerRadius(8),
                Padding = new Avalonia.Thickness(4),
                Child = calendar
            }
        };

        var field = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#8E8E93")),
            BorderThickness = new Avalonia.Thickness(1),
            CornerRadius = new Avalonia.CornerRadius(6),
            Padding = new Avalonia.Thickness(12, 8),
            MinHeight = 40,
            MinWidth = 220,
            Width = TryGetDoubleProp(node, "width", out var w) ? w : 260,
            HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Center),
            Margin = new Avalonia.Thickness(16, 8),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = row
        };
        popup.PlacementTarget = field;

        // Keep Popup in the visual tree as a sibling overlay host.
        var root = new Panel
        {
            HorizontalAlignment = field.HorizontalAlignment,
            Children = { field, popup }
        };

        field.PointerPressed += (_, e) =>
        {
            popup.IsOpen = !popup.IsOpen;
            e.Handled = true;
        };

        void ApplySelected(DateTime? nowDate, bool dispatch)
        {
            display.Text = nowDate is { } nd ? nd.ToString(displayFmt, enUs) : "";
            popup.IsOpen = false;
            if (!dispatch) return;
            if (GetProp(node, "onChange") is not StBlock changeBlock) return;
            EnqueueMvuWork(() => changeBlock.Value(FormatDateOnly(nowDate)));
        }

        var last = FormatDateOnly(selected);
        calendar.SelectedDatesChanged += (_, _) =>
        {
            var nowDate = calendar.SelectedDate;
            var now = FormatDateOnly(nowDate);
            if (string.Equals(now, last, StringComparison.Ordinal))
            {
                popup.IsOpen = false;
                return;
            }
            last = now;
            ApplySelected(nowDate, dispatch: true);
        };

        return root;
    }

    private static bool TryParseDateOnly(string raw, out DateTime date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        return DateTime.TryParseExact(
                   raw.Trim(),
                   new[] { "yyyy-MM-dd", "M/d/yyyy", "MM/dd/yyyy", "yyyy/MM/dd" },
                   System.Globalization.CultureInfo.InvariantCulture,
                   System.Globalization.DateTimeStyles.None,
                   out date) ||
               DateTime.TryParse(
                   raw.Trim(),
                   System.Globalization.CultureInfo.InvariantCulture,
                   System.Globalization.DateTimeStyles.None,
                   out date);
    }

    private static string FormatDateOnly(DateTime? date)
        => date is { } d
            ? d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
            : "";

    /// <summary>
    /// MAUI CommunityToolkit <c>AvatarView</c> — clipped image with optional asymmetric
    /// corner radii and solid/gradient stroke (GravatarImageSource sample chrome).
    /// </summary>
    private sealed class DrawingSurfaceState
    {
        public required Border Root { get; init; }
        public required Canvas Canvas { get; init; }
        public required Border PreviewRoot { get; init; }
        public required Avalonia.Controls.Image PreviewImage { get; init; }
        public int ClearEpoch { get; set; } = -1;
        public int SeedNonce { get; set; } = -1;
        public int PreviewNonce { get; set; } = -1;
        public bool MultiLine { get; set; } = true;
        public bool ClearOnFinish { get; set; }
        public IBrush LineBrush { get; set; } = Brushes.Green;
        public double LineWidth { get; set; } = 5;
        public Avalonia.Controls.Shapes.Polyline? Current { get; set; }
        public StBlock? OnLineStarted { get; set; }
        public StBlock? OnLineCompleted { get; set; }
        public StBlock? OnLineCancelled { get; set; }
        public StBlock? OnPoint { get; set; }
        public bool HandlersWired { get; set; }
        public bool LayoutWired { get; set; }
    }

    /// <summary>BugSweeper Board — grass/soil checkerboard with tap flag / double-tap expose.</summary>
    private sealed class BugBoardSurface
    {
        private enum TileStatus { Hidden, Flagged, Exposed }

        private readonly BugTile[,] _tiles;
        private readonly Action<Action> _enqueueMvu;
        private readonly Random _rng = new();
        private int _generation = -1;
        private bool _started;
        private bool _initialized;
        private bool _ended;
        private bool _suppressEvents;

        public int Rows { get; }
        public int Cols { get; }
        public int Bugs { get; set; }
        public Border Root { get; }
        public StBlock? OnFlagged { get; set; }
        public StBlock? OnStarted { get; set; }
        public StBlock? OnEnded { get; set; }

        public BugBoardSurface(
            int rows,
            int cols,
            int bugs,
            Func<string, Bitmap?> resolveBitmap,
            Action<Action> enqueueMvu)
        {
            Rows = rows;
            Cols = cols;
            Bugs = bugs;
            _ = resolveBitmap;
            _enqueueMvu = enqueueMvu;
            _tiles = new BugTile[rows, cols];

            var grid = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            for (var r = 0; r < rows; r++)
                grid.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            for (var c = 0; c < cols; c++)
                grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

            for (var r = 0; r < rows; r++)
            {
                for (var c = 0; c < cols; c++)
                {
                    var tile = new BugTile(r, c, OnTileStatusChanged, ScheduleSingleTap, ExposeTile);
                    _tiles[r, c] = tile;
                    Grid.SetRow(tile.Chrome, r);
                    Grid.SetColumn(tile.Chrome, c);
                    grid.Children.Add(tile.Chrome);
                }
            }

            // Wooden BoardFrame / BoardClip come from remigrated Card wrappers; host is the grass grid only.
            Root = new Border
            {
                CornerRadius = new Avalonia.CornerRadius(13),
                ClipToBounds = true,
                Padding = new Avalonia.Thickness(0),
                Child = grid,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = new SolidColorBrush(Color.Parse("#A9D66E"))
            };
            NewGame();
        }

        public void ApplyGeneration(int generation)
        {
            if (generation == _generation) return;
            _generation = generation;
            NewGame();
        }

        private void NewGame()
        {
            _suppressEvents = true;
            foreach (var tile in _tiles)
                tile.Initialize();
            _suppressEvents = false;
            _started = false;
            _initialized = false;
            _ended = false;
            FireFlagged(0);
        }

        private void ScheduleSingleTap(BugTile tile)
        {
            tile.CancelPendingTap();
            var cts = new CancellationTokenSource();
            tile.PendingTap = cts;
            var token = cts.Token;
            _ = Task.Delay(280, token).ContinueWith(t =>
            {
                if (t.IsCanceled || _ended) return;
                Dispatcher.UIThread.Post(() =>
                {
                    if (_ended || token.IsCancellationRequested) return;
                    ToggleFlag(tile);
                });
            }, TaskScheduler.Default);
        }

        private void ExposeTile(BugTile tile)
        {
            tile.CancelPendingTap();
            if (_ended) return;
            tile.Status = TileStatus.Exposed;
        }

        private void ToggleFlag(BugTile tile)
        {
            if (_ended) return;
            if (tile.Status == TileStatus.Hidden)
                tile.Status = TileStatus.Flagged;
            else if (tile.Status == TileStatus.Flagged)
                tile.Status = TileStatus.Hidden;
        }

        private void OnTileStatusChanged(BugTile tile, TileStatus status)
        {
            if (_suppressEvents || _ended) return;

            if (!_started)
            {
                _started = true;
                var started = OnStarted;
                if (started is not null)
                    _enqueueMvu(() => started.Value());
            }

            var flagged = 0;
            foreach (var t in _tiles)
            {
                if (t.Status == TileStatus.Flagged)
                    flagged++;
            }
            FireFlagged(flagged);

            if (status == TileStatus.Exposed)
            {
                if (!_initialized)
                {
                    DefineNewBoard(tile.Row, tile.Col);
                    _initialized = true;
                }

                if (tile.IsBug)
                {
                    EndGame(won: false);
                    return;
                }

                if (tile.SurroundingBugCount == 0)
                {
                    CycleNeighbors(tile.Row, tile.Col, (nr, nc) =>
                    {
                        _tiles[nr, nc].Status = TileStatus.Exposed;
                    });
                }
            }

            var hasWon = true;
            foreach (var t in _tiles)
            {
                if (t.IsBug && t.Status != TileStatus.Flagged) hasWon = false;
                if (!t.IsBug && t.Status != TileStatus.Exposed) hasWon = false;
            }
            if (hasWon)
                EndGame(won: true);
        }

        private void EndGame(bool won)
        {
            if (_ended) return;
            _ended = true;
            var ended = OnEnded;
            if (ended is not null)
                _enqueueMvu(() => ended.Value(won));
        }

        private void FireFlagged(int count)
        {
            var flagged = OnFlagged;
            if (flagged is not null)
                _enqueueMvu(() => flagged.Value(count));
        }

        private void DefineNewBoard(int tappedRow, int tappedCol)
        {
            var bugCount = 0;
            var guard = 0;
            while (bugCount < Bugs && guard++ < Bugs * 200)
            {
                var row = _rng.Next(Rows);
                var col = _rng.Next(Cols);
                if (_tiles[row, col].IsBug) continue;
                if (row >= tappedRow - 1 && row <= tappedRow + 1 &&
                    col >= tappedCol - 1 && col <= tappedCol + 1)
                    continue;
                _tiles[row, col].IsBug = true;
                CycleNeighbors(row, col, (nr, nc) => _tiles[nr, nc].SurroundingBugCount++);
                bugCount++;
            }
        }

        private void CycleNeighbors(int row, int col, Action<int, int> callback)
        {
            var minRow = Math.Max(0, row - 1);
            var maxRow = Math.Min(Rows - 1, row + 1);
            var minCol = Math.Max(0, col - 1);
            var maxCol = Math.Min(Cols - 1, col + 1);
            for (var nr = minRow; nr <= maxRow; nr++)
            {
                for (var nc = minCol; nc <= maxCol; nc++)
                {
                    if (nr != row || nc != col)
                        callback(nr, nc);
                }
            }
        }

        private sealed class BugTile
        {
            private static readonly IBrush Grass = new SolidColorBrush(Color.Parse("#A9D66E"));
            private static readonly IBrush GrassAlt = new SolidColorBrush(Color.Parse("#9CCB61"));
            private static readonly IBrush Soil = new SolidColorBrush(Color.Parse("#EBD9B7"));
            private static readonly IBrush SoilAlt = new SolidColorBrush(Color.Parse("#E2CEA8"));
            private static readonly IBrush BugFill = new SolidColorBrush(Color.Parse("#F7B5A8"));
            private static readonly Color[] CountColors =
            {
                Color.Parse("#1F64C8"), Color.Parse("#2D7D32"), Color.Parse("#C62828"),
                Color.Parse("#6A3AB2"), Color.Parse("#A3561A"), Color.Parse("#00838F"),
                Color.Parse("#3A3A3A"), Color.Parse("#757575")
            };

            private readonly Action<BugTile, TileStatus> _onChanged;
            private readonly Action<BugTile> _onSingle;
            private readonly Action<BugTile> _onDouble;
            private TileStatus _status = TileStatus.Hidden;
            private readonly TextBlock _label;
            private readonly Avalonia.Controls.Image _flagImage;
            private readonly Avalonia.Controls.Image _bugImage;
            private bool _doNotFire;

            public int Row { get; }
            public int Col { get; }
            public bool IsBug { get; set; }
            public int SurroundingBugCount { get; set; }
            public Border Chrome { get; }
            public CancellationTokenSource? PendingTap { get; set; }

            public TileStatus Status
            {
                get => _status;
                set
                {
                    if (_status == value) return;
                    _status = value;
                    switch (_status)
                    {
                        case TileStatus.Hidden:
                            Chrome.Child = null;
                            break;
                        case TileStatus.Flagged:
                            Chrome.Child = _flagImage;
                            break;
                        case TileStatus.Exposed:
                            Chrome.Child = IsBug ? _bugImage : _label;
                            _label.Text = SurroundingBugCount > 0 ? SurroundingBugCount.ToString() : " ";
                            if (SurroundingBugCount is >= 1 and <= 8)
                                _label.Foreground = new SolidColorBrush(CountColors[SurroundingBugCount - 1]);
                            break;
                    }
                    UpdateColors();
                    if (!_doNotFire)
                        _onChanged(this, _status);
                }
            }

            public BugTile(
                int row,
                int col,
                Action<BugTile, TileStatus> onChanged,
                Action<BugTile> onSingle,
                Action<BugTile> onDouble)
            {
                Row = row;
                Col = col;
                _onChanged = onChanged;
                _onSingle = onSingle;
                _onDouble = onDouble;
                _label = new TextBlock
                {
                    Text = " ",
                    FontSize = 18,
                    FontWeight = FontWeight.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextAlignment = TextAlignment.Center
                };
                _flagImage = new Avalonia.Controls.Image
                {
                    Stretch = Stretch.Uniform,
                    Margin = new Avalonia.Thickness(4)
                };
                _bugImage = new Avalonia.Controls.Image
                {
                    Stretch = Stretch.Uniform,
                    Margin = new Avalonia.Thickness(4)
                };
                Chrome = new Border
                {
                    Padding = new Avalonia.Thickness(2),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                Chrome.Tapped += (_, _) => _onSingle(this);
                Chrome.DoubleTapped += (_, _) => _onDouble(this);
                UpdateColors();
            }

            public void BindImages(Bitmap? flag, Bitmap? bug)
            {
                if (flag is not null) _flagImage.Source = flag;
                if (bug is not null) _bugImage.Source = bug;
            }

            public void Initialize()
            {
                CancelPendingTap();
                _doNotFire = true;
                Status = TileStatus.Hidden;
                IsBug = false;
                SurroundingBugCount = 0;
                _doNotFire = false;
                Chrome.Child = null;
                UpdateColors();
            }

            public void CancelPendingTap()
            {
                try { PendingTap?.Cancel(); } catch { /* ignore */ }
                PendingTap?.Dispose();
                PendingTap = null;
            }

            private void UpdateColors()
            {
                var alt = (Row + Col) % 2 == 1;
                if (_status != TileStatus.Exposed)
                    Chrome.Background = alt ? GrassAlt : Grass;
                else if (IsBug)
                    Chrome.Background = BugFill;
                else
                    Chrome.Background = alt ? SoilAlt : Soil;
            }
        }

        // Re-bind asset bitmaps after Assets are copied / Live project root is known.
        public void RefreshTileImages(Func<string, Bitmap?> resolve)
        {
            var flag = resolve("flag.png");
            var bug = resolve("ladybug.png");
            foreach (var tile in _tiles)
                tile.BindImages(flag, bug);
        }
    }

    /// <summary>
    /// MAUI CameraView → retained Avalonia Image fed by FlashCap (Mac FaceTime / AVFoundation).
    /// Survives MVU rebuilds so the capture session is not torn down each Start/Stop dispatch.
    /// </summary>
    private Control BuildOrUpdateCameraView(StWidgetNode node)
    {
        var previewing = GetProp(node, "isPreviewing") is true || HasFlag(node, "isPreviewing");
        if (Equals(GetProp(node, "isPreviewing"), false))
            previewing = false;
        var height = Math.Max(120, GetDoubleProp(node, "height", 240));
        var width = TryGetDoubleProp(node, "width", out var wProp) && wProp > 0 ? wProp : 0;
        var named = PropAsString(GetProp(node, "cameraName")) ?? "";
        var captureSeq = (int)Math.Round(GetDoubleProp(node, "captureSeq", 0));

        EnsureCameraHost();
        if (_cameraPreviewImage is null || _cameraPreviewChrome is null)
        {
            _cameraPreviewImage = new Avalonia.Controls.Image
            {
                Stretch = Stretch.UniformToFill,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            _cameraPreviewChrome = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#1C1C1E")),
                CornerRadius = new Avalonia.CornerRadius(12),
                ClipToBounds = true,
                Child = new Grid
                {
                    Children =
                    {
                        _cameraPreviewImage,
                        new TextBlock
                        {
                            Name = "CameraStatusLabel",
                            Text = "Camera",
                            Foreground = new SolidColorBrush(Color.Parse("#90CAF9")),
                            FontSize = 13,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Bottom,
                            Margin = new Avalonia.Thickness(8),
                            TextAlignment = TextAlignment.Center
                        }
                    }
                }
            };
        }

        DetachFromVisualParent(_cameraPreviewChrome);
        _cameraPreviewChrome.Height = height;
        if (width > 0)
        {
            _cameraPreviewChrome.Width = width;
            _cameraPreviewChrome.HorizontalAlignment = HorizontalAlignment.Center;
        }
        else
        {
            _cameraPreviewChrome.Width = double.NaN;
            _cameraPreviewChrome.HorizontalAlignment = HorizontalAlignment.Stretch;
        }

        // Status overlay label (second grid child).
        if (_cameraPreviewChrome.Child is Grid g && g.Children.OfType<TextBlock>().FirstOrDefault() is { } statusLabel)
        {
            var device = !string.IsNullOrWhiteSpace(named)
                ? named
                : (_cameraHost?.DeviceName
                   ?? LiveCameraPreviewHost.ListCameraNames().FirstOrDefault()
                   ?? "No camera");
            var line = previewing
                ? (string.IsNullOrWhiteSpace(_cameraStatusText) ? "Preview · " + device : _cameraStatusText)
                : "Preview off · " + device;
            statusLabel.Text = line;
        }

        if (previewing)
        {
            if (_cameraHost is not null && !_cameraHost.IsRunning)
            {
                _ = StartCameraPreviewSafeAsync();
            }
        }
        else if (_cameraHost is { IsRunning: true })
        {
            _ = _cameraHost.StopAsync();
        }

        // Defer capture so we never write files / touch FlashCap buffers mid-tree rebuild.
        if (captureSeq > 0)
        {
            var seq = captureSeq;
            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed) return;
                try { _cameraHost?.HandleCaptureRequest(seq); }
                catch (Exception ex)
                {
                    _cameraStatusText = "Capture failed: " + ex.Message;
                    _stateBar.Text = _cameraStatusText;
                }
            }, DispatcherPriority.Background);
        }

        return _cameraPreviewChrome;
    }

    /// <summary>
    /// MAUI Game of Life <c>AbsoluteLayout</c> culture plate → retained Avalonia cell grid.
    /// Tap toggles life; <c>isRunning:</c> advances Conway generations every <c>tickMs:</c>.
    /// </summary>
    private Control BuildOrUpdateLifeBoard(StWidgetNode node)
    {
        var key = PropAsString(GetProp(node, "boardKey")) ?? "life";
        key = key.Trim().TrimStart('#');
        if (string.IsNullOrWhiteSpace(key)) key = "life";

        var hasExplicitHeight = TryGetDoubleProp(node, "height", out var heightProp) && heightProp > 0;
        var tickMs = Math.Max(50, (int)Math.Round(GetDoubleProp(node, "tickMs", 250)));
        var generation = (int)Math.Round(GetDoubleProp(node, "boardGeneration", 0));
        var running = GetProp(node, "isRunning") is true || HasFlag(node, "isRunning");
        if (Equals(GetProp(node, "isRunning"), false))
            running = false;

        var liveBrush = ParseBrush(GetProp(node, "liveColor"))
            ?? new SolidColorBrush(Color.Parse("#1F8A4C"));
        var deadBrush = ParseBrush(GetProp(node, "deadColor"))
            ?? new SolidColorBrush(Color.Parse("#E9F1DF"));

        if (!_lifeBoards.TryGetValue(key, out var surface))
        {
            surface = new LifeBoardSurface(EnqueueMvuWork);
            _lifeBoards[key] = surface;
        }

        surface.OnStopped = GetProp(node, "onStopped") as StBlock;
        surface.LiveBrush = liveBrush;
        surface.DeadBrush = deadBrush;
        surface.TickMs = tickMs;
        surface.ApplyGeneration(generation);
        surface.SetRunning(running);

        DetachFromVisualParent(surface.Root);
        if (hasExplicitHeight)
        {
            surface.Root.Height = Math.Max(160, heightProp);
            surface.Root.MinHeight = Math.Max(160, heightProp);
        }
        else
        {
            surface.Root.ClearValue(Layoutable.HeightProperty);
            surface.Root.MinHeight = 160;
        }
        surface.Root.HorizontalAlignment = HorizontalAlignment.Stretch;
        surface.Root.VerticalAlignment = VerticalAlignment.Stretch;
        return surface.Root;
    }

    private sealed class LifeBoardSurface
    {
        private const int MaxCellSize = 30;
        private const int CellSpacing = 2;
        private const int MaxCellCount = 400;

        private readonly Action<Action> _enqueueMvu;
        private readonly Canvas _canvas;
        private readonly List<LifeCellChrome> _cells = new();
        private readonly List<(int X, int Y)> _alive = new();
        private readonly DispatcherTimer _timer;

        private int _cols;
        private int _rows;
        private int _cellSize;
        private int _xMargin;
        private int _yMargin;
        private bool[,]? _grid;
        private int _generation = -1;
        private bool _running;

        public Border Root { get; }
        public StBlock? OnStopped { get; set; }
        public IBrush LiveBrush { get; set; } = new SolidColorBrush(Color.Parse("#1F8A4C"));
        public IBrush DeadBrush { get; set; } = new SolidColorBrush(Color.Parse("#E9F1DF"));
        public int TickMs { get; set; } = 250;

        public LifeBoardSurface(Action<Action> enqueueMvu)
        {
            _enqueueMvu = enqueueMvu;
            _canvas = new Canvas
            {
                ClipToBounds = true,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = Brushes.Transparent
            };
            Root = new Border
            {
                Background = Brushes.Transparent,
                ClipToBounds = true,
                Child = _canvas,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (_, _) => OnTimerTick();
            Root.SizeChanged += (_, _) => Relayout();
        }

        public void ApplyGeneration(int generation)
        {
            if (generation == _generation) return;
            _generation = generation;
            _alive.Clear();
            CreateGridArray();
            PaintCells();
        }

        public void SetRunning(bool running)
        {
            _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(50, TickMs));
            if (running == _running)
            {
                if (running && !_timer.IsEnabled)
                    _timer.Start();
                if (!running && _timer.IsEnabled)
                    _timer.Stop();
                return;
            }

            _running = running;
            if (_running)
                _timer.Start();
            else
                _timer.Stop();
        }

        private void Relayout()
        {
            var width = Root.Bounds.Width;
            var height = Root.Bounds.Height;
            if (width < 8 || height < 8) return;

            var cols = (int)Math.Round(width / MaxCellSize);
            var rows = (int)Math.Round(height / MaxCellSize);
            int cellSize;
            if (cols * rows > MaxCellCount)
            {
                cellSize = (int)Math.Sqrt((width * height) / MaxCellCount);
                cols = Math.Max(1, (int)(width / cellSize));
                rows = Math.Max(1, (int)(height / cellSize));
            }
            else
            {
                cols = Math.Max(1, cols);
                rows = Math.Max(1, rows);
                cellSize = (int)Math.Min(width / cols, height / rows);
            }

            var xMargin = (int)((width - cols * cellSize) / 2);
            var yMargin = (int)((height - rows * cellSize) / 2);

            var sizeChanged = cols != _cols || rows != _rows || cellSize != _cellSize
                              || xMargin != _xMargin || yMargin != _yMargin;
            if (!sizeChanged && _cells.Count == cols * rows) return;

            // Drop lives outside the new bounds (MAUI !Wrap).
            _alive.RemoveAll(c => c.X < 0 || c.X >= cols || c.Y < 0 || c.Y >= rows);

            _cols = cols;
            _rows = rows;
            _cellSize = cellSize;
            _xMargin = xMargin;
            _yMargin = yMargin;
            CreateGridArray();
            RebuildCells();
            PaintCells();
        }

        private void RebuildCells()
        {
            _canvas.Children.Clear();
            _cells.Clear();
            var count = _cols * _rows;
            for (var i = 0; i < count; i++)
            {
                var col = i / _rows;
                var row = i % _rows;
                var chrome = new Border
                {
                    CornerRadius = new Avalonia.CornerRadius(4),
                    Background = DeadBrush,
                    Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
                };
                var cell = new LifeCellChrome(col, row, chrome);
                chrome.PointerPressed += (_, e) =>
                {
                    if (e.GetCurrentPoint(chrome).Properties.IsLeftButtonPressed)
                        Toggle(cell.Col, cell.Row);
                };
                Canvas.SetLeft(chrome, col * _cellSize + _xMargin + CellSpacing / 2.0);
                Canvas.SetTop(chrome, row * _cellSize + _yMargin + CellSpacing / 2.0);
                chrome.Width = Math.Max(2, _cellSize - CellSpacing);
                chrome.Height = Math.Max(2, _cellSize - CellSpacing);
                _canvas.Children.Add(chrome);
                _cells.Add(cell);
            }
        }

        private void Toggle(int x, int y)
        {
            if (_grid is null || x < 0 || y < 0 || x >= _cols || y >= _rows) return;
            var alive = !_grid[x, y];
            if (alive)
            {
                if (!_alive.Contains((x, y)))
                    _alive.Add((x, y));
            }
            else
            {
                _alive.Remove((x, y));
            }

            CreateGridArray();
            PaintCells();
        }

        private void OnTimerTick()
        {
            if (!_running) return;
            var lifeLeft = Tick();
            PaintCells();
            if (!lifeLeft)
            {
                _running = false;
                _timer.Stop();
                if (OnStopped is StBlock stopped)
                    _enqueueMvu(() => stopped.Value());
            }
        }

        private bool Tick()
        {
            if (_grid is null || _cols <= 0 || _rows <= 0)
            {
                _alive.Clear();
                return false;
            }

            var next = new List<(int X, int Y)>();
            for (var x = 0; x < _cols; x++)
            {
                for (var y = 0; y < _rows; y++)
                {
                    var count = 0;
                    for (var xi = x - 1; xi <= x + 1; xi++)
                    for (var yi = y - 1; yi <= y + 1; yi++)
                    {
                        if (xi >= 0 && yi >= 0 && xi < _cols && yi < _rows && _grid[xi, yi])
                            count++;
                    }

                    if (count == 3 || (count == 4 && _grid[x, y]))
                        next.Add((x, y));
                }
            }

            _alive.Clear();
            _alive.AddRange(next);
            CreateGridArray();
            return _alive.Count > 0;
        }

        private void CreateGridArray()
        {
            if (_cols <= 0 || _rows <= 0)
            {
                _grid = null;
                return;
            }

            _grid = new bool[_cols, _rows];
            foreach (var (x, y) in _alive)
            {
                if (x >= 0 && y >= 0 && x < _cols && y < _rows)
                    _grid[x, y] = true;
            }
        }

        private void PaintCells()
        {
            if (_grid is null) return;
            foreach (var cell in _cells)
            {
                var alive = cell.Col < _cols && cell.Row < _rows && _grid[cell.Col, cell.Row];
                cell.Chrome.Background = alive ? LiveBrush : DeadBrush;
            }
        }

        private sealed class LifeCellChrome(int col, int row, Border chrome)
        {
            public int Col { get; } = col;
            public int Row { get; } = row;
            public Border Chrome { get; } = chrome;
        }
    }

    /// <summary>
    /// MAUI BugSweeper <c>Board</c> → retained Avalonia garden-bed grid.
    /// Tap flags / unflags; double-tap exposes (first expose is always safe).
    /// </summary>
    private Control BuildOrUpdateBugBoard(StWidgetNode node)
    {
        var key = PropAsString(GetProp(node, "boardKey")) ?? "board";
        key = key.Trim().TrimStart('#');
        if (string.IsNullOrWhiteSpace(key)) key = "board";

        var rows = Math.Max(1, (int)Math.Round(GetDoubleProp(node, "rows", 9)));
        var cols = Math.Max(1, (int)Math.Round(GetDoubleProp(node, "cols", 9)));
        var bugs = Math.Max(1, (int)Math.Round(GetDoubleProp(node, "bugs", 10)));
        var generation = (int)Math.Round(GetDoubleProp(node, "boardGeneration", 0));
        var height = Math.Max(200, GetDoubleProp(node, "height", 360));

        if (!_bugBoards.TryGetValue(key, out var surface) ||
            surface.Rows != rows ||
            surface.Cols != cols)
        {
            surface = new BugBoardSurface(
                rows,
                cols,
                bugs,
                TryResolveBitmap,
                EnqueueMvuWork);
            _bugBoards[key] = surface;
        }

        surface.Bugs = bugs;
        surface.OnFlagged = GetProp(node, "onFlagged") as StBlock;
        surface.OnStarted = GetProp(node, "onStarted") as StBlock;
        surface.OnEnded = GetProp(node, "onEnded") as StBlock;
        surface.RefreshTileImages(TryResolveBitmap);
        surface.ApplyGeneration(generation);

        DetachFromVisualParent(surface.Root);
        surface.Root.Height = height;
        surface.Root.MinHeight = height;
        surface.Root.HorizontalAlignment = HorizontalAlignment.Stretch;
        surface.Root.VerticalAlignment = VerticalAlignment.Stretch;
        return surface.Root;
    }

    private void EnsureCameraHost()
    {
        if (_cameraHost is not null) return;
        _cameraHost = new LiveCameraPreviewHost
        {
            StatusChanged = text =>
            {
                _cameraStatusText = text ?? "";
                Dispatcher.UIThread.Post(() =>
                {
                    if (_isClosed) return;
                    if (_cameraPreviewChrome?.Child is Grid g &&
                        g.Children.OfType<TextBlock>().FirstOrDefault() is { } label)
                        label.Text = _cameraStatusText;
                    RefreshStateBar();
                });
            },
            FrameReady = bmp =>
            {
                if (_isClosed)
                {
                    try { bmp.Dispose(); } catch { /* ignore */ }
                    return;
                }

                // Swap source first, dispose previous on next idle so Avalonia is not
                // still sampling a disposed Bitmap mid-frame (Capture rebuilds race this).
                var old = _cameraPreviewBitmap;
                _cameraPreviewBitmap = bmp;
                if (_cameraPreviewImage is not null)
                    _cameraPreviewImage.Source = bmp;
                if (old is not null)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        try { old.Dispose(); } catch { /* ignore */ }
                    }, DispatcherPriority.Background);
                }
            },
            CaptureSaved = path =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (_isClosed) return;
                    _stateBar.Text = "Camera capture: " + path;
                });
            }
        };
    }

    private async Task StartCameraPreviewSafeAsync()
    {
        try
        {
            if (_cameraHost is null) return;
            await _cameraHost.StartAsync(_lifetimeCts.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _cameraStatusText = "Camera error: " + ex.Message;
            Dispatcher.UIThread.Post(() =>
            {
                if (_isClosed) return;
                if (_cameraPreviewChrome?.Child is Grid g &&
                    g.Children.OfType<TextBlock>().FirstOrDefault() is { } label)
                    label.Text = _cameraStatusText;
                _stateBar.Text = _cameraStatusText;
            });
        }
    }

    private static void DetachFromVisualParent(Control control)
    {
        // Cached DrawingView/Preview survive MVU rebuilds; must leave the old tree first.
        switch (control.Parent)
        {
            case Panel panel:
                panel.Children.Remove(control);
                break;
            case Decorator decorator when ReferenceEquals(decorator.Child, control):
                decorator.Child = null;
                break;
            case ContentControl content when ReferenceEquals(content.Content, control):
                content.Content = null;
                break;
        }
    }

    private static void SyncDrawingSurfaceSize(DrawingSurfaceState state, double fallbackW, double fallbackH)
    {
        var bw = state.Root.Bounds.Width;
        var bh = state.Root.Bounds.Height;
        var w = bw > 1 ? bw : (state.Root.Width > 1 ? state.Root.Width : fallbackW);
        var h = bh > 1 ? bh : (state.Root.Height > 1 ? state.Root.Height : fallbackH);
        if (w <= 1) w = fallbackW;
        if (h <= 1) h = fallbackH;
        state.Canvas.Width = w;
        state.Canvas.Height = h;
    }

    private DrawingSurfaceState GetOrCreateDrawingSurface(string key, double w, double h, IBrush fill)
    {
        if (_drawingSurfaces.TryGetValue(key, out var state))
            return state;

        var canvas = new Canvas
        {
            Width = w,
            Height = h,
            Background = Brushes.Transparent,
            ClipToBounds = true
        };
        var root = new Border
        {
            MinHeight = h,
            Height = h,
            Background = fill,
            CornerRadius = new Avalonia.CornerRadius(0),
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Avalonia.Thickness(0),
            ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Child = canvas
        };
        var previewImage = new Avalonia.Controls.Image
        {
            Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var previewRoot = new Border
        {
            MinHeight = h,
            Height = h,
            Background = new SolidColorBrush(Color.Parse("#9E9E9E")),
            ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Child = previewImage
        };
        state = new DrawingSurfaceState
        {
            Root = root,
            Canvas = canvas,
            PreviewRoot = previewRoot,
            PreviewImage = previewImage
        };
        _drawingSurfaces[key] = state;
        return state;
    }

    private Control BuildDrawingViewControl(StWidgetNode node)
    {
        var key = PropAsString(GetProp(node, "drawingKey")) ?? "drawing";
        key = key.Trim().TrimStart('#');
        if (string.IsNullOrWhiteSpace(key)) key = "drawing";

        var hasWidth = TryGetDoubleProp(node, "width", out var width) && width > 1;
        var w = hasWidth ? width : 300;
        var h = TryGetDoubleProp(node, "height", out var height) && height > 1 ? height : 200;
        var lineWidth = TryGetDoubleProp(node, "lineWidth", out var lw) ? Math.Max(1, lw) : 5;
        var lineBrush = ParseBrush(GetProp(node, "lineColor") ?? GetProp(node, "stroke"))
                        ?? Brushes.Green;
        var clearEpoch = TryGetDoubleProp(node, "clearEpoch", out var ce) ? (int)ce
            : TryGetDoubleProp(node, "canvasEpoch", out var ce2) ? (int)ce2 : 0;
        var seedNonce = TryGetDoubleProp(node, "seedNonce", out var sn) ? (int)sn : 0;
        var previewNonce = TryGetDoubleProp(node, "previewNonce", out var pn) ? (int)pn : 0;
        var previewMode = (PropAsString(GetProp(node, "previewMode")) ?? "snapshot").Trim().TrimStart('#');
        var multiLine = IsTruthyProp(GetProp(node, "multiLine") ?? GetProp(node, "isMultiLineModeEnabled") ?? true);
        var clearOnFinish = IsTruthyProp(GetProp(node, "clearOnFinish") ?? GetProp(node, "shouldClearOnFinish"));

        IBrush fill =
            ParseAvatarFillBrush(node)
            ?? ParseBrush(GetProp(node, "backgroundColor"))
            ?? new SolidColorBrush(Color.Parse("#FAFAFA"));

        var state = GetOrCreateDrawingSurface(key, w, h, fill);
        DetachFromVisualParent(state.Root);

        // MAUI DrawingView spans the page width (Grid * columns) — stretch unless an explicit width is set.
        state.Root.Height = h;
        state.Root.MinHeight = h;
        state.Root.CornerRadius = new Avalonia.CornerRadius(0);
        state.Root.BorderBrush = Brushes.Transparent;
        state.Root.BorderThickness = new Avalonia.Thickness(0);
        state.Root.Background = fill;
        state.Root.HorizontalAlignment = HorizontalAlignment.Stretch;
        state.Root.VerticalAlignment = VerticalAlignment.Top;
        if (hasWidth)
        {
            state.Root.Width = w;
        }
        else
        {
            state.Root.ClearValue(Layoutable.WidthProperty);
            state.Root.Width = double.NaN;
        }

        state.PreviewRoot.Height = h;
        state.PreviewRoot.MinHeight = h;
        state.PreviewRoot.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (hasWidth) state.PreviewRoot.Width = w;
        else
        {
            state.PreviewRoot.ClearValue(Layoutable.WidthProperty);
            state.PreviewRoot.Width = double.NaN;
        }

        SyncDrawingSurfaceSize(state, w, h);
        state.LineBrush = lineBrush;
        state.LineWidth = lineWidth;
        state.MultiLine = multiLine;
        state.ClearOnFinish = clearOnFinish;
        state.OnLineStarted = GetProp(node, "onLineStarted") as StBlock;
        state.OnLineCompleted = GetProp(node, "onLineCompleted") as StBlock;
        state.OnLineCancelled = GetProp(node, "onLineCancelled") as StBlock;
        state.OnPoint = (GetProp(node, "onPoint") ?? GetProp(node, "onPointDrawn")) as StBlock;

        if (state.ClearEpoch != clearEpoch)
        {
            state.Canvas.Children.Clear();
            state.Current = null;
            state.ClearEpoch = clearEpoch;
        }

        if (state.SeedNonce != seedNonce)
        {
            var delta = seedNonce - state.SeedNonce;
            state.SeedNonce = seedNonce;
            if (seedNonce > 0 && delta > 0)
            {
                var count = Math.Clamp(delta, 1, 8);
                for (var i = 0; i < count; i++)
                    SeedDrawingLine(state, Math.Max(w, state.Canvas.Width), h, randomColor: true);
            }
        }

        if (state.PreviewNonce != previewNonce)
        {
            state.PreviewNonce = previewNonce;
            if (previewNonce > 0)
            {
                var pw = Math.Max(w, state.Canvas.Width > 1 ? state.Canvas.Width : w);
                if (string.Equals(previewMode, "random", StringComparison.OrdinalIgnoreCase))
                    RenderRandomLinesToPreview(state, pw, h);
                else
                    SnapshotDrawingCanvasToPreview(state);
            }
        }

        if (!state.HandlersWired)
        {
            WireDrawingSurface(state);
            state.HandlersWired = true;
        }

        if (!state.LayoutWired)
        {
            state.Root.LayoutUpdated += (_, _) => SyncDrawingSurfaceSize(state, w, h);
            state.LayoutWired = true;
        }

        return state.Root;
    }

    private Control BuildDrawingPreviewControl(StWidgetNode node)
    {
        var key = PropAsString(GetProp(node, "drawingKey") ?? GetProp(node, "previewKey")) ?? "drawing";
        key = key.Trim().TrimStart('#');
        if (string.IsNullOrWhiteSpace(key)) key = "drawing";
        var hasWidth = TryGetDoubleProp(node, "width", out var width) && width > 1;
        var w = hasWidth ? width : 300;
        var h = TryGetDoubleProp(node, "height", out var height) && height > 1 ? height : 200;
        var fill = ParseBrush(GetProp(node, "backgroundColor"))
                   ?? new SolidColorBrush(Color.Parse("#9E9E9E"));
        var state = GetOrCreateDrawingSurface(key, w, h, Brushes.Transparent);
        DetachFromVisualParent(state.PreviewRoot);
        state.PreviewRoot.Height = h;
        state.PreviewRoot.MinHeight = h;
        state.PreviewRoot.Background = fill;
        state.PreviewRoot.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (hasWidth) state.PreviewRoot.Width = w;
        else
        {
            state.PreviewRoot.ClearValue(Layoutable.WidthProperty);
            state.PreviewRoot.Width = double.NaN;
        }
        return state.PreviewRoot;
    }

    private void WireDrawingSurface(DrawingSurfaceState state)
    {
        var canvas = state.Canvas;
        canvas.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Cross);

        canvas.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(canvas).Properties.IsLeftButtonPressed)
                return;
            e.Handled = true;
            e.Pointer.Capture(canvas);
            var pt = e.GetPosition(canvas);
            if (!state.MultiLine)
                canvas.Children.Clear();
            state.Current = new Avalonia.Controls.Shapes.Polyline
            {
                Stroke = state.LineBrush,
                StrokeThickness = state.LineWidth,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
                Points = new List<Avalonia.Point> { pt }
            };
            canvas.Children.Add(state.Current);
            // Do not dispatch started/point mid-stroke — MVU rebuild reparents the cached
            // Border and drops pointer capture (MAUI logs those events without tearing down).
        };

        canvas.PointerMoved += (_, e) =>
        {
            if (state.Current is null) return;
            if (!e.GetCurrentPoint(canvas).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            var pt = e.GetPosition(canvas);
            state.Current.Points.Add(pt);
        };

        canvas.PointerReleased += (_, e) =>
        {
            var stroke = state.Current;
            if (stroke is null) return;
            e.Handled = true;
            // Clear Current before Capture(null) — release fires CaptureLost, which must not NRE / cancel.
            var count = stroke.Points?.Count ?? 0;
            state.Current = null;
            e.Pointer.Capture(null);
            if (state.ClearOnFinish)
                canvas.Children.Clear();
            // MAUI OnDrawingLineCompleted → GestureImage shows the latest stroke render.
            SnapshotDrawingCanvasToPreview(state);
            if (state.OnLineCompleted is StBlock completed)
                EnqueueMvuWork(() => completed.Value(count));
        };

        canvas.PointerCaptureLost += (_, _) =>
        {
            if (state.Current is null) return;
            state.Current = null;
            if (state.OnLineCancelled is StBlock cancelled)
                EnqueueMvuWork(() => cancelled.Value());
        };
    }

    private static void SeedDrawingLine(DrawingSurfaceState state, double w, double h, bool randomColor = false)
    {
        var pts = new List<Avalonia.Point>(10);
        var padW = Math.Max(1, w - 10);
        var padH = Math.Max(1, h - 10);
        for (var i = 0; i < 10; i++)
        {
            pts.Add(new Avalonia.Point(
                1 + Random.Shared.NextDouble() * padW,
                1 + Random.Shared.NextDouble() * padH));
        }

        IBrush stroke = state.LineBrush;
        if (randomColor)
        {
            stroke = new SolidColorBrush(Color.FromRgb(
                (byte)Random.Shared.Next(40, 230),
                (byte)Random.Shared.Next(40, 230),
                (byte)Random.Shared.Next(40, 230)));
        }

        state.Canvas.Children.Add(new Avalonia.Controls.Shapes.Polyline
        {
            Stroke = stroke,
            StrokeThickness = Math.Max(state.LineWidth, 10),
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Points = pts
        });
    }

    private static void SnapshotDrawingCanvasToPreview(DrawingSurfaceState state)
    {
        try
        {
            var root = state.Root;
            var pixelW = Math.Max(1, (int)Math.Ceiling(Math.Max(root.Bounds.Width, root.Width > 0 ? root.Width : 300)));
            var pixelH = Math.Max(1, (int)Math.Ceiling(Math.Max(root.Bounds.Height, root.Height > 0 ? root.Height : 200)));
            if (pixelW <= 1 || pixelH <= 1)
            {
                pixelW = Math.Max(1, (int)Math.Ceiling(state.Canvas.Width > 0 ? state.Canvas.Width : 300));
                pixelH = Math.Max(1, (int)Math.Ceiling(state.Canvas.Height > 0 ? state.Canvas.Height : 200));
            }

            var bitmap = new RenderTargetBitmap(new PixelSize(pixelW, pixelH), new Vector(96, 96));
            root.Measure(new Size(pixelW, pixelH));
            root.Arrange(new Rect(0, 0, pixelW, pixelH));
            bitmap.Render(root);
            state.PreviewImage.Source = bitmap;
        }
        catch
        {
            // Preview is best-effort; ink canvas remains usable.
        }
    }

    private static void RenderRandomLinesToPreview(DrawingSurfaceState state, double w, double h)
    {
        try
        {
            var pixelW = Math.Max(1, (int)Math.Ceiling(w > 0 ? w : 300));
            var pixelH = Math.Max(1, (int)Math.Ceiling(h > 0 ? h : 200));
            var canvas = new Canvas
            {
                Width = pixelW,
                Height = pixelH,
                Background = new SolidColorBrush(Color.Parse("#9E9E9E"))
            };
            for (var line = 0; line < 2; line++)
            {
                var pts = new List<Avalonia.Point>(10);
                var padW = Math.Max(1, pixelW - 10);
                var padH = Math.Max(1, pixelH - 10);
                for (var i = 0; i < 10; i++)
                {
                    pts.Add(new Avalonia.Point(
                        1 + Random.Shared.NextDouble() * padW,
                        1 + Random.Shared.NextDouble() * padH));
                }
                canvas.Children.Add(new Avalonia.Controls.Shapes.Polyline
                {
                    Stroke = new SolidColorBrush(Color.FromRgb(
                        (byte)Random.Shared.Next(40, 230),
                        (byte)Random.Shared.Next(40, 230),
                        (byte)Random.Shared.Next(40, 230))),
                    StrokeThickness = 10,
                    StrokeLineCap = PenLineCap.Round,
                    StrokeJoin = PenLineJoin.Round,
                    Points = pts
                });
            }

            var host = new Border
            {
                Width = pixelW,
                Height = pixelH,
                Background = new SolidColorBrush(Color.Parse("#9E9E9E")),
                Child = canvas
            };
            var bitmap = new RenderTargetBitmap(new PixelSize(pixelW, pixelH), new Vector(96, 96));
            host.Measure(new Size(pixelW, pixelH));
            host.Arrange(new Rect(0, 0, pixelW, pixelH));
            bitmap.Render(host);
            state.PreviewImage.Source = bitmap;
        }
        catch
        {
            // Preview is best-effort.
        }
    }

    private Control BuildOrUpdateSlider(StWidgetNode node)
    {
        // Accept min:/max: and MAUI-style minimum:/maximum:.
        var min = TryGetDoubleProp(node, "min", out var minV) ? minV
            : GetDoubleProp(node, "minimum", 0);
        var max = TryGetDoubleProp(node, "max", out var maxV) ? maxV
            : GetDoubleProp(node, "maximum", 1);
        if (max < min) (min, max) = (max, min);
        var value = Math.Clamp(GetDoubleProp(node, "value", min), min, max);
        var keyRaw = PropAsString(GetProp(node, "sliderKey") ?? GetProp(node, "focusKey")) ?? "slider";
        var key = keyRaw.Trim().TrimStart('#');
        if (string.IsNullOrWhiteSpace(key)) key = "slider";

        if (!_slidersByKey.TryGetValue(key, out var surface))
        {
            var slider = new Slider
            {
                Minimum = min,
                Maximum = max,
                Value = value,
                MinHeight = 44,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Focusable = true
            };
            surface = new SliderSurface
            {
                Slider = slider,
                LastCommitted = value
            };
            _slidersByKey[key] = surface;
        }
        else if (!surface.Dragging)
        {
            DetachFromVisualParent(surface.Slider);
            surface.Slider.Minimum = min;
            surface.Slider.Maximum = max;
            // A model-driven value (e.g. video position ticks) is not a user change: do not echo onChange.
            surface.LastCommitted = value;
            if (Math.Abs(surface.Slider.Value - value) > 0.0001)
                surface.Slider.Value = value;
        }

        // HOST_PARITY: SliderAccentTrack — MAUI MinimumTrackColor / ThumbColor / MaximumTrackColor.
        ApplyMauiSliderChrome(
            surface.Slider,
            ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color")),
            ParseBrush(GetProp(node, "backgroundColor")));

        if (!surface.HandlersWired && GetProp(node, "onChange") is StBlock sliderChange)
        {
            surface.HandlersWired = true;
            var held = surface;
            void CommitIfChanged()
            {
                if (Math.Abs(held.Slider.Value - held.LastCommitted) < 0.0001) return;
                held.LastCommitted = held.Slider.Value;
                EnqueueMvuWork(() => sliderChange.Value(held.Slider.Value));
            }

            held.Slider.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
            {
                if (e.GetCurrentPoint(held.Slider).Properties.IsLeftButtonPressed ||
                    e.GetCurrentPoint(held.Slider).Properties.IsRightButtonPressed ||
                    e.Pointer.Type == PointerType.Touch ||
                    e.Pointer.Type == PointerType.Pen)
                    held.Dragging = true;
            }, RoutingStrategies.Tunnel, handledEventsToo: true);
            held.Slider.AddHandler(InputElement.PointerReleasedEvent, (_, _) =>
            {
                if (!held.Dragging) return;
                held.Dragging = false;
                CommitIfChanged();
            }, RoutingStrategies.Tunnel, handledEventsToo: true);
            held.Slider.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) =>
            {
                if (!held.Dragging) return;
                held.Dragging = false;
                CommitIfChanged();
            }, RoutingStrategies.Bubble, handledEventsToo: true);
            // Live tip % while the thumb moves. Dragging skips detach so this rebuild
            // does not drop pointer capture.
            held.Slider.ValueChanged += (_, _) => CommitIfChanged();
        }

        return surface.Slider;
    }

    private static void ApplyMauiSliderChrome(Slider slider, IBrush? accent, IBrush? maxTrack)
    {
        if (accent is not null)
        {
            slider.Foreground = accent;
            slider.Resources["SliderTrackValueFill"] = accent;
            slider.Resources["SliderTrackValueFillPointerOver"] = accent;
            slider.Resources["SliderTrackValueFillPressed"] = accent;
            slider.Resources["SliderThumbBackground"] = accent;
            slider.Resources["SliderThumbBackgroundPointerOver"] = accent;
            slider.Resources["SliderThumbBackgroundPressed"] = accent;
        }
        if (maxTrack is not null)
        {
            slider.Resources["SliderTrackFill"] = maxTrack;
            slider.Resources["SliderTrackFillPointerOver"] = maxTrack;
            slider.Resources["SliderTrackFillPressed"] = maxTrack;
        }
        // MAUI Mac slider: ~4pt track and a short capsule thumb.
        slider.Resources["SliderTrackThemeHeight"] = 4d;
        slider.Resources["SliderHorizontalThumbWidth"] = 22d;
        slider.Resources["SliderHorizontalThumbHeight"] = 16d;
        slider.Resources["SliderThumbCornerRadius"] = new Avalonia.CornerRadius(8);
        // MAUI Mac slider track is about 4pt; Fluent's default hairline is thinner.
        slider.TemplateApplied -= ThickenMauiSliderTrack;
        slider.TemplateApplied += ThickenMauiSliderTrack;
        ThickenMauiSlider(slider);
    }

    private static void ThickenMauiSliderTrack(object? sender, Avalonia.Controls.Primitives.TemplateAppliedEventArgs e)
    {
        if (sender is Slider slider)
            ThickenMauiSlider(slider);
    }

    private static void ThickenMauiSlider(Slider slider)
    {
        foreach (var visual in slider.GetVisualDescendants())
        {
            if (visual is Avalonia.Controls.Shapes.Rectangle rect &&
                rect.Bounds.Width > 24 &&
                rect.Bounds.Height > 0 &&
                rect.Bounds.Height < 3.5)
                rect.Height = 4;
            else if (visual is Border border &&
                     border.Bounds.Width > 24 &&
                     border.Bounds.Height > 0 &&
                     border.Bounds.Height < 3.5)
                border.Height = 4;
        }
    }

    private static bool IsWidgetDisabled(StWidgetNode node)
    {
        var enabled = GetProp(node, "enabled");
        return enabled is false ||
               (enabled is string enabledStr && bool.TryParse(enabledStr, out var parsed) && !parsed);
    }

    /// <summary>
    /// Fluent Button paints hover/press on PART_ContentPresenter from these resources.
    /// Setting them keeps the MAUI fill and still uses Fluent :pressed scale(0.98).
    /// </summary>
    private static void ApplyFluentButtonPressChrome(
        Button btn,
        IBrush idle,
        IBrush hover,
        IBrush pressed,
        IBrush foreground,
        IBrush border)
    {
        btn.Resources["ButtonBackground"] = idle;
        btn.Resources["ButtonBackgroundPointerOver"] = hover;
        btn.Resources["ButtonBackgroundPressed"] = pressed;
        btn.Resources["ButtonForeground"] = foreground;
        btn.Resources["ButtonForegroundPointerOver"] = foreground;
        btn.Resources["ButtonForegroundPressed"] = foreground;
        btn.Resources["ButtonBorderBrush"] = border;
        btn.Resources["ButtonBorderBrushPointerOver"] = border;
        btn.Resources["ButtonBorderBrushPressed"] = border;
    }

    private void ApplyDisabledButtonChrome(Control btn, Control content, StWidgetNode node)
    {
        if (ParseBrush(GetProp(node, "disabledBackgroundColor")) is { } disabledBg)
        {
            if (btn is Border border)
                border.Background = disabledBg;
            else if (btn is Button button)
            {
                button.Background = disabledBg;
                button.Resources["ButtonBackground"] = disabledBg;
                button.Resources["ButtonBackgroundDisabled"] = disabledBg;
            }
        }
        if (ParseBrush(GetProp(node, "disabledForegroundColor")) is not { } disabledFg)
            return;
        if (content is TextBlock label)
            label.Foreground = disabledFg;
        else if (content is Panel panel)
        {
            foreach (var child in panel.Children.OfType<TextBlock>())
                child.Foreground = disabledFg;
        }
    }

    private static Avalonia.Controls.Primitives.ScrollBarVisibility ResolveScrollBarVisibility(
        object? raw,
        Avalonia.Controls.Primitives.ScrollBarVisibility fallback)
    {
        var text = raw is StSymbol sym ? sym.Name : raw?.ToString()?.TrimStart('#');
        if (string.IsNullOrWhiteSpace(text))
            return fallback;
        return text.Trim().ToLowerInvariant() switch
        {
            "never" or "hidden" => Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
            "disabled" => Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            "always" or "visible" => Avalonia.Controls.Primitives.ScrollBarVisibility.Visible,
            "auto" or "default" => Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            _ => fallback
        };
    }

    private FontFamily? ResolveWorkspaceFontFamily(object? raw)
        => ResolveWorkspaceFontWithTraits(raw)?.Family;

    private (FontFamily Family, FontWeight Weight, FontStyle Style)? ResolveWorkspaceFontWithTraits(object? raw)
    {
        var name = PropAsString(raw)?.Trim().TrimStart('#');
        if (string.IsNullOrWhiteSpace(name)) return null;
        // Avalonia built-ins / CSS stacks pass through.
        if (name.Contains(',', StringComparison.Ordinal) ||
            name.Contains("sans", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("serif", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("mono", StringComparison.OrdinalIgnoreCase))
            return (new FontFamily(name), FontWeight.Normal, FontStyle.Normal);

        // file://…ttf silently becomes Helvetica; file://…#Family fails. Register Assets
        // via WorkspaceFontCollection and resolve as fonts:TalkDSLWorkspace#Family.
        return WorkspaceFontCollection.ResolveWithTraits(_workspace.ProjectRoot, name);
    }

    /// <summary>
    /// MAUI SfCircularChart doughnut (DeveloperBalance task categories).
    /// Slices start at 3 o'clock and run clockwise. Labels sit outside the ring.
    /// </summary>
    private Control BuildDoughnutChart(StWidgetNode node)
    {
        var slices = new List<(string Title, double Value, IBrush Brush)>();
        if (GetProp(node, "slices") is System.Collections.IEnumerable rawSlices)
        {
            foreach (var item in rawSlices)
            {
                if (item is not Dictionary<object, object?> dict) continue;
                var title = DoughnutField(dict, "title")?.ToString()?.TrimStart('#') ?? "";
                if (string.IsNullOrWhiteSpace(title)) continue;
                var valueRaw = DoughnutField(dict, "value") ?? DoughnutField(dict, "count");
                if (valueRaw is null || !double.TryParse(
                        Convert.ToString(valueRaw, System.Globalization.CultureInfo.InvariantCulture),
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out var value) || value <= 0)
                    continue;
                var brush = ParseBrush(DoughnutField(dict, "color"))
                            ?? new SolidColorBrush(Color.Parse("#512BD4"));
                slices.Add((title, value, brush));
            }
        }

        var width = TryGetDoubleProp(node, "width", out var w) ? w : 560;
        var height = TryGetDoubleProp(node, "height", out var h) ? h : 250;
        var canvas = new Canvas
        {
            Width = width,
            Height = height,
            HorizontalAlignment = HorizontalAlignment.Center,
            ClipToBounds = false
        };
        if (slices.Count == 0)
            return canvas;

        var total = slices.Sum(s => s.Value);
        var cx = width / 2;
        var cy = height / 2;
        var outer = Math.Min(width, height) * 0.30;
        var inner = outer * 0.68;
        var labelBrush = new SolidColorBrush(Color.Parse(_userAppThemeIsDark ? "#C3C3C3" : "#0D0D0D"));
        const double fontSize = 18;
        var angle = 0.0;

        Point OnCircle(double radius, double radians) =>
            new(cx + radius * Math.Cos(radians), cy + radius * Math.Sin(radians));

        foreach (var slice in slices)
        {
            var sweep = slice.Value / total * Math.PI * 2;
            if (sweep >= Math.PI * 2) sweep = Math.PI * 2 - 0.001;
            var a0 = angle;
            var a1 = angle + sweep;
            angle = a1;

            var geo = new PathGeometry();
            var fig = new PathFigure { StartPoint = OnCircle(outer, a0), IsClosed = true };
            AddDoughnutArc(fig, OnCircle, outer, a0, a1, SweepDirection.Clockwise);
            fig.Segments.Add(new LineSegment { Point = OnCircle(inner, a1) });
            AddDoughnutArc(fig, OnCircle, inner, a1, a0, SweepDirection.CounterClockwise);
            geo.Figures.Add(fig);
            canvas.Children.Add(new Avalonia.Controls.Shapes.Path
            {
                Data = geo,
                Fill = slice.Brush,
                StrokeThickness = 0
            });

            var mid = (a0 + a1) / 2;
            var edge = OnCircle(outer + 1, mid);
            var right = Math.Cos(mid) >= 0;
            var endX = right ? cx + outer + 28 : cx - outer - 28;
            canvas.Children.Add(new Avalonia.Controls.Shapes.Line
            {
                StartPoint = edge,
                EndPoint = new Point(endX, edge.Y),
                Stroke = slice.Brush,
                StrokeThickness = 3
            });

            var count = Math.Abs(slice.Value - Math.Round(slice.Value)) < 0.001
                ? ((int)Math.Round(slice.Value)).ToString(System.Globalization.CultureInfo.InvariantCulture)
                : slice.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            var text = slice.Title + ": " + count;
            var label = new TextBlock
            {
                Text = text,
                FontSize = fontSize,
                Foreground = labelBrush
            };
            var textWidth = text.Length * fontSize * 0.52;
            Canvas.SetLeft(label, right ? endX + 8 : endX - 8 - textWidth);
            Canvas.SetTop(label, edge.Y - fontSize * 0.65);
            canvas.Children.Add(label);
        }

        return canvas;
    }

    private Control BuildRadialGaugeChart(StWidgetNode node)
    {
        // HOST_PARITY: RadialGaugeChart
        var gauge = new RadialGaugeControl
        {
            Minimum = GaugeNumber(node, "minimum", 60),
            Maximum = GaugeNumber(node, "maximum", 90),
            Current = GaugeNumber(node, "current", 71),
            Desired = GaugeNumber(node, "desired", 76),
            Unit = PropAsString(GetProp(node, "unit")) ?? "°",
            MinHeight = 88,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        if (TryParseThickness(GetProp(node, "margin"), out var margin))
            gauge.Margin = margin;
        return gauge;
    }

    private Control BuildBarGaugeChart(StWidgetNode node)
    {
        // HOST_PARITY: BarGaugeChart
        var gauge = new BarGaugeControl
        {
            Minimum = GaugeNumber(node, "minimum", 0),
            Maximum = GaugeNumber(node, "maximum", 100),
            Current = GaugeNumber(node, "current", 80),
            Unit = PropAsString(GetProp(node, "unit")) ?? "%",
            MinHeight = 56,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        if (TryParseThickness(GetProp(node, "margin"), out var margin))
            gauge.Margin = margin;
        return gauge;
    }

    private double GaugeNumber(StWidgetNode node, string key, double fallback)
    {
        var raw = GetProp(node, key);
        if (raw is null) return fallback;
        try { return Convert.ToDouble(raw, System.Globalization.CultureInfo.InvariantCulture); }
        catch { return fallback; }
    }

    private sealed class RadialGaugeControl : Control
    {
        public double Minimum { get; set; } = 60;
        public double Maximum { get; set; } = 90;
        public double Current { get; set; } = 71;
        public double Desired { get; set; } = 76;
        public string Unit { get; set; } = "°";

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            var w = Bounds.Width;
            var h = Bounds.Height;
            if (w < 16 || h < 16) return;

            var min = Minimum;
            var max = Maximum <= min ? min + 1 : Maximum;
            var range = max - min;
            double Sweep(double value) => 180.0 * Math.Clamp((value - min) / range, 0, 1);

            var scale = w / 465.0;
            var stroke = Math.Max(4, scale * 28.0);
            var radius = Math.Max(18, w / 2.0 - 4 * stroke);
            var cx = w / 2;
            var cy = h / 2.0 + radius / 3.7;
            var fontSize = Math.Max(9, 24.0 * scale);
            const double captionMargin = 12;
            var track = new SolidColorBrush(Color.Parse("#D4D4D4"));
            var currentBrush = new SolidColorBrush(Color.Parse("#174A51"));
            var desiredBrush = new SolidColorBrush(Color.Parse("#378D93"));
            var caption = Brushes.Black;

            DrawGaugeArc(context, cx, cy, radius, 180, 180, track, stroke);
            if (Desired >= Current)
            {
                DrawGaugeArc(context, cx, cy, radius, 180, Sweep(Desired), desiredBrush, stroke);
                DrawGaugeArc(context, cx, cy, radius, 180, Sweep(Current), currentBrush, stroke);
            }
            else
            {
                DrawGaugeArc(context, cx, cy, radius, 180, Sweep(Current), currentBrush, stroke);
                DrawGaugeArc(context, cx, cy, radius, 180, Sweep(Desired), desiredBrush, stroke);
            }

            var mid = min + range / 2;
            DrawGaugeText(context, $"{FormatGauge(min)}{Unit}", caption, fontSize, cx - radius - stroke - captionMargin, cy, true);
            DrawGaugeText(context, $"{FormatGauge(mid)}{Unit}", caption, fontSize, cx, cy - radius - stroke - 2 * scale, true);
            DrawGaugeText(context, $"{FormatGauge(max)}{Unit}", caption, fontSize, cx + radius + stroke + captionMargin, cy, true);
            DrawGaugeText(context, $"Current: {FormatGauge(Current)}{Unit}", currentBrush, fontSize, cx, cy - radius * 1.8 / 4, true);
            DrawGaugeText(context, $"Desired: {FormatGauge(Desired)}{Unit}", desiredBrush, fontSize, cx, cy - radius * 0.9 / 4, true);
        }
    }

    private sealed class BarGaugeControl : Control
    {
        public double Minimum { get; set; }
        public double Maximum { get; set; } = 100;
        public double Current { get; set; } = 80;
        public string Unit { get; set; } = "%";

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            var w = Bounds.Width;
            var h = Bounds.Height;
            if (w < 16 || h < 12) return;

            var min = Minimum;
            var max = Maximum <= min ? min + 1 : Maximum;
            var pct = Math.Clamp((Current - min) / (max - min), 0, 1);
            var scale = w / 465.0;
            var stroke = Math.Max(4, scale * 21.0);
            var y = h / 2.0 - stroke + 16;
            var track = new Pen(new SolidColorBrush(Color.Parse("#D4D4D4")), stroke) { LineCap = PenLineCap.Round };
            var fill = new Pen(new SolidColorBrush(Color.Parse("#174A51")), stroke) { LineCap = PenLineCap.Round };
            context.DrawLine(track, new Point(0, y), new Point(w, y));
            if (pct > 0)
                context.DrawLine(fill, new Point(0, y), new Point(w * pct, y));
            DrawGaugeText(context, $"{FormatGauge(Current)}{Unit}", new SolidColorBrush(Color.Parse("#283748")), Math.Max(9, 16.0 * scale), w / 2.0 + stroke - 12, h / 2.0 + 16, true);
        }
    }

    private static void DrawGaugeArc(
        DrawingContext context, double cx, double cy, double radius,
        double startDeg, double sweepDeg, IBrush brush, double stroke)
    {
        if (sweepDeg <= 0.2) return;
        var start = startDeg * Math.PI / 180.0;
        var end = (startDeg + sweepDeg) * Math.PI / 180.0;
        var p0 = new Point(cx + radius * Math.Cos(start), cy + radius * Math.Sin(start));
        var p1 = new Point(cx + radius * Math.Cos(end), cy + radius * Math.Sin(end));
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(p0, false);
            g.ArcTo(p1, new Size(radius, radius), 0, sweepDeg > 180, SweepDirection.Clockwise);
        }
        context.DrawGeometry(null, new Pen(brush, stroke) { LineCap = PenLineCap.Round }, geo);
    }

    private static void DrawGaugeText(
        DrawingContext context, string text, IBrush brush, double size, double x, double y, bool center)
    {
        var formatted = new FormattedText(
            text,
            System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI", FontStyle.Normal, FontWeight.Bold),
            size,
            brush);
        var left = center ? x - formatted.Width / 2 : x;
        context.DrawText(formatted, new Point(left, y - formatted.Height / 2));
    }

    private static string FormatGauge(double value)
        => Math.Abs(value - Math.Round(value)) < 0.05
            ? ((int)Math.Round(value)).ToString(System.Globalization.CultureInfo.InvariantCulture)
            : value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    private static void AddDoughnutArc(
        PathFigure figure,
        Func<double, double, Point> onCircle,
        double radius,
        double from,
        double to,
        SweepDirection direction)
    {
        var delta = to - from;
        var abs = Math.Abs(delta);
        if (abs < 0.0001) return;
        if (abs > Math.PI * 1.999)
        {
            var mid = from + delta / 2;
            figure.Segments.Add(new ArcSegment
            {
                Point = onCircle(radius, mid),
                Size = new Size(radius, radius),
                SweepDirection = direction,
                IsLargeArc = false
            });
            figure.Segments.Add(new ArcSegment
            {
                Point = onCircle(radius, to),
                Size = new Size(radius, radius),
                SweepDirection = direction,
                IsLargeArc = false
            });
            return;
        }

        figure.Segments.Add(new ArcSegment
        {
            Point = onCircle(radius, to),
            Size = new Size(radius, radius),
            SweepDirection = direction,
            IsLargeArc = abs > Math.PI
        });
    }

    private static object? DoughnutField(Dictionary<object, object?> dict, string name)
    {
        foreach (var kv in dict)
        {
            var key = kv.Key is StSymbol sym
                ? sym.Name
                : kv.Key?.ToString()?.TrimStart('#');
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
                return kv.Value;
        }
        return null;
    }

    /// <summary>
    /// HOST_PARITY: GraphicsViewAnalogClock — MAUI GraphicsView + GraphicsDrawable analog clock.
    /// Host timer invalidates every 100ms so hands track DateTime.Now without MVU rebuilds.
    /// </summary>
    private Control BuildGraphicsViewControl(StWidgetNode node)
    {
        var kind = (PropAsString(GetProp(node, "drawable")) ?? "clock").TrimStart('#');
        var w = TryGetDoubleProp(node, "width", out var width) ? width : 300;
        var h = TryGetDoubleProp(node, "height", out var height) ? height : 300;
        if (!string.Equals(kind, "clock", StringComparison.OrdinalIgnoreCase))
        {
            return new Border
            {
                Width = w,
                Height = h,
                Background = Brushes.Transparent,
                Child = new TextBlock
                {
                    Text = $"GraphicsView:{kind}",
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        // MAUI DemoSurface HorizontalOptions=Center. Return a content-sized clock with Center
        // alignment; Card ApplyCardChildAlignment + Border ArrangeCore pack it mid-card.
        // Do not wrap in a Stretch Grid/Panel — that left/bottom-packs a fixed-size canvas.
        return new AnalogClockControl
        {
            Width = w,
            Height = h,
            IsDark = _userAppThemeIsDark,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    /// <summary>MAUI ControlGallery GraphicsDrawable — marks + hour/minute/second hands.</summary>
    private sealed class AnalogClockControl : Control
    {
        private readonly DispatcherTimer _timer =
            new() { Interval = TimeSpan.FromMilliseconds(100) };

        public bool IsDark { get; set; }

        public AnalogClockControl()
        {
            _timer.Tick += (_, _) => InvalidateVisual();
            AttachedToVisualTree += (_, _) =>
            {
                if (!_timer.IsEnabled)
                    _timer.Start();
            };
            DetachedFromVisualTree += (_, _) => _timer.Stop();
            if (this.IsAttachedToVisualTree())
                _timer.Start();
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            var bounds = Bounds;
            if (bounds.Width < 2 || bounds.Height < 2)
                return;

            var handColor = Color.Parse(IsDark ? "#F4F2FA" : "#17151F");
            var markBrush = new SolidColorBrush(Color.Parse("#8C879F"));
            var handBrush = new SolidColorBrush(handColor);
            var secondBrush = new SolidColorBrush(Color.Parse("#F43F5E"));

            var cx = bounds.Width / 2;
            var cy = bounds.Height / 2;
            var scale = Math.Min(bounds.Width / 200.0, bounds.Height / 200.0);
            // MAUI: Translate(center) then Scale. Avalonia (A*B) applies A then B, so use
            // Scale * Translation — Translation * Scale scales the offset and packs bottom-right.
            using (context.PushTransform(
                       Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(cx, cy)))
            {
                for (var angle = 0; angle < 360; angle += 6)
                {
                    var r = angle % 30 == 0 ? 4.0 : 2.0;
                    using (context.PushTransform(Matrix.CreateRotation(angle * Math.PI / 180.0)))
                        context.DrawEllipse(markBrush, null, new Rect(-r, -90 - r, r * 2, r * 2));
                }

                var now = DateTime.Now;
                var hourDeg = 30 * (now.Hour % 12) + now.Minute / 2.0;
                var minuteDeg = 6 * now.Minute + now.Second / 10.0;
                var secondDeg = 6 * now.Second + now.Millisecond * 0.006;

                void Hand(IBrush brush, double thickness, double degrees, double y0, double y1)
                {
                    var pen = new Pen(brush, thickness) { LineCap = PenLineCap.Round };
                    using (context.PushTransform(Matrix.CreateRotation(degrees * Math.PI / 180.0)))
                        context.DrawLine(pen, new Avalonia.Point(0, y0), new Avalonia.Point(0, y1));
                }

                Hand(handBrush, 20, hourDeg, 0, -50);
                Hand(handBrush, 10, minuteDeg, 0, -70);
                Hand(secondBrush, 2, secondDeg, 10, -80);
            }
        }
    }

    /// <summary>
    /// HOST_PARITY: PolylineShape — MAUI Shapes Polyline from a PointCollection string.
    /// Aspect Uniform + width/height scales points to fit (ControlGallery PolylineDemo).
    /// </summary>
    private Control BuildPolylineControl(StWidgetNode node)
    {
        var raw = PropAsString(GetProp(node, "points")) ?? "";
        var pts = ParseShapePoints(raw);
        var stroke = ParseBrush(GetProp(node, "stroke") ?? GetProp(node, "borderColor"))
            ?? new SolidColorBrush(Color.Parse("#F43F5E"));
        var thick = TryGetDoubleProp(node, "strokeThickness", out var st) ? st : 3;
        if (thick <= 0) thick = 3;
        var joinRaw = (PropAsString(GetProp(node, "strokeLineJoin")) ?? "round").TrimStart('#').ToLowerInvariant();
        var join = joinRaw switch
        {
            "bevel" => PenLineJoin.Bevel,
            "miter" => PenLineJoin.Miter,
            _ => PenLineJoin.Round
        };
        var aspectRaw = (PropAsString(GetProp(node, "aspect")) ?? "uniform").TrimStart('#').ToLowerInvariant();
        var stretch = aspectRaw switch
        {
            "none" => Stretch.None,
            "fill" => Stretch.Fill,
            "uniformtofill" => Stretch.UniformToFill,
            _ => Stretch.Uniform
        };
        var hasW = TryGetDoubleProp(node, "width", out var wReq);
        var hasH = TryGetDoubleProp(node, "height", out var hReq);
        if (pts.Count < 2)
        {
            return new Border
            {
                Width = hasW ? wReq : 48,
                Height = hasH ? hReq : 48,
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        var points = new Avalonia.Points();
        double boxW;
        double boxH;
        if (stretch != Stretch.None && (hasW || hasH))
        {
            foreach (var p in pts)
                points.Add(p);
            boxW = hasW ? wReq : 260;
            boxH = hasH ? hReq : 160;
        }
        else
        {
            var minX = pts.Min(p => p.X);
            var minY = pts.Min(p => p.Y);
            var maxX = pts.Max(p => p.X);
            var maxY = pts.Max(p => p.Y);
            var pad = Math.Max(thick, 1);
            boxW = hasW ? wReq : Math.Max(pad * 2, maxX - minX + pad * 2);
            boxH = hasH ? hReq : Math.Max(pad * 2, maxY - minY + pad * 2);
            foreach (var p in pts)
                points.Add(new Avalonia.Point(p.X - minX + pad, p.Y - minY + pad));
            stretch = Stretch.None;
        }

        return new Avalonia.Controls.Shapes.Polyline
        {
            Points = points,
            Stroke = stroke,
            StrokeThickness = thick,
            StrokeJoin = join,
            Stretch = stretch,
            Width = boxW,
            Height = boxH,
            HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Center),
            VerticalAlignment = ResolveVerticalAlignment(node, VerticalAlignment.Center)
        };
    }

    /// <summary>
    /// HOST_PARITY: PolygonShape — MAUI Shapes Polygon from a PointCollection string.
    /// </summary>
    private Control BuildPolygonControl(StWidgetNode node)
    {
        var raw = PropAsString(GetProp(node, "points")) ?? "";
        var pts = ParseShapePoints(raw);
        var fill = ParseBrush(GetProp(node, "fill") ?? GetProp(node, "backgroundColor"))
            ?? new SolidColorBrush(Color.Parse("#7C5CFF"));
        var stroke = ParseBrush(GetProp(node, "stroke") ?? GetProp(node, "borderColor"));
        var thick = TryGetDoubleProp(node, "strokeThickness", out var st) ? st : 0;
        if (stroke is not null && thick <= 0)
            thick = 3;
        if (pts.Count < 3)
        {
            return new Border
            {
                Width = 48,
                Height = 48,
                Background = fill,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        var minX = pts.Min(p => p.X);
        var minY = pts.Min(p => p.Y);
        var maxX = pts.Max(p => p.X);
        var maxY = pts.Max(p => p.Y);
        var pad = Math.Max(thick, 1);
        var w = Math.Max(pad * 2, maxX - minX + pad * 2);
        var h = Math.Max(pad * 2, maxY - minY + pad * 2);
        var shifted = new Avalonia.Points();
        foreach (var p in pts)
            shifted.Add(new Avalonia.Point(p.X - minX + pad, p.Y - minY + pad));

        return new Avalonia.Controls.Shapes.Polygon
        {
            Points = shifted,
            Fill = fill,
            Stroke = stroke,
            StrokeThickness = thick,
            Stretch = Stretch.None,
            Width = w,
            Height = h,
            HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Center),
            VerticalAlignment = ResolveVerticalAlignment(node, VerticalAlignment.Center)
        };
    }

    /// <summary>Parse MAUI PointCollection text: "0 48, 0 144, 96 150" or "0,48 0,144".</summary>
    private static List<Avalonia.Point> ParseShapePoints(string raw)
    {
        var result = new List<Avalonia.Point>();
        if (string.IsNullOrWhiteSpace(raw))
            return result;
        var nums = new List<double>();
        foreach (var tok in raw.Replace(',', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (double.TryParse(tok, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var n))
                nums.Add(n);
        }
        for (var i = 0; i + 1 < nums.Count; i += 2)
            result.Add(new Avalonia.Point(nums[i], nums[i + 1]));
        return result;
    }

    /// <summary>
    /// HOST_PARITY: LineShape — MAUI Shapes Line between (x1,y1) and (x2,y2).
    /// </summary>
    private Control BuildLineControl(StWidgetNode node)
    {
        var x1 = GetDoubleProp(node, "x1", 0);
        var y1 = GetDoubleProp(node, "y1", 0);
        var x2 = GetDoubleProp(node, "x2", 0);
        var y2 = GetDoubleProp(node, "y2", 0);
        var stroke = ParseBrush(GetProp(node, "stroke") ?? GetProp(node, "strokeColor"))
            ?? new SolidColorBrush(Color.Parse("#F43F5E"));
        var thick = TryGetDoubleProp(node, "strokeThickness", out var st) ? st : 4;
        if (thick <= 0) thick = 4;
        var capRaw = (PropAsString(GetProp(node, "strokeLineCap")) ?? "round").TrimStart('#').ToLowerInvariant();
        var cap = capRaw switch
        {
            "flat" or "butt" => PenLineCap.Flat,
            "square" => PenLineCap.Square,
            _ => PenLineCap.Round
        };

        var minX = Math.Min(x1, x2);
        var minY = Math.Min(y1, y2);
        var maxX = Math.Max(x1, x2);
        var maxY = Math.Max(y1, y2);
        var pad = thick;
        var w = Math.Max(thick * 2, maxX - minX + pad * 2);
        var h = Math.Max(thick * 2, maxY - minY + pad * 2);

        return new Avalonia.Controls.Shapes.Line
        {
            StartPoint = new Avalonia.Point(x1 - minX + pad, y1 - minY + pad),
            EndPoint = new Avalonia.Point(x2 - minX + pad, y2 - minY + pad),
            Stroke = stroke,
            StrokeThickness = thick,
            StrokeLineCap = cap,
            Stretch = Stretch.None,
            Width = w,
            Height = h,
            HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Center),
            VerticalAlignment = ResolveVerticalAlignment(node, VerticalAlignment.Center)
        };
    }

    /// <summary>
    /// HOST_PARITY: WebViewSource &amp; WebViewLocalAssetWasm — MAUI WebView / BlazorWebView loads source:
    /// (URL, inline HTML, or asset:// local WASM bundle) in a native web engine (WKWebView on macOS).
    /// </summary>
    private Control BuildWebViewControl(StWidgetNode node)
    {
        var source = PropAsString(GetProp(node, "source"))?.Trim() ?? "";
        if (source.Length == 0)
            source = "about:blank";
        if (source.StartsWith("asset://", StringComparison.OrdinalIgnoreCase))
        {
            var resolved = LocalWebAssetServer.TryResolveAssetUrl(_workspace?.ProjectRoot, source);
            if (!string.IsNullOrWhiteSpace(resolved))
                source = resolved;
        }

        if (OperatingSystem.IsMacOS() && MacOsWkWebView.IsAvailable)
        {
            var web = new LiveWebViewControl
            {
                Source = source,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                MinHeight = 200
            };
            if (TryGetDoubleProp(node, "height", out var h) && h > 0)
                web.Height = h;
            if (TryGetDoubleProp(node, "width", out var w) && w > 0)
                web.Width = w;
            return web;
        }

        return LiveWebViewControl.BuildFallback(source);
    }

    /// <summary>
    /// HOST_PARITY: VideoPlayback — MAUI Video (URL / ResourceVideoSource / FileVideoSource) in AVPlayerView.
    /// A relative source is a bundled asset under the workspace <c>Assets/</c>.
    /// </summary>
    private readonly Dictionary<string, LiveVideoControl> _videosByKey = new(StringComparer.Ordinal);

    private static async Task<string?> PickMediaAsync(Control anchor, string kind)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { CanOpen: true } storage)
            return null;
        var image = kind.Equals("image", StringComparison.OrdinalIgnoreCase);
        var files = await storage.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = image ? "Choose a photo" : "Choose a video",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                image
                    ? new Avalonia.Platform.Storage.FilePickerFileType("Images") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.heic", "*.gif" } }
                    : new Avalonia.Platform.Storage.FilePickerFileType("Videos") { Patterns = new[] { "*.mp4", "*.m4v", "*.mov" } }
            }
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private Control BuildVideoControl(StWidgetNode node)
    {
        var source = PropAsString(GetProp(node, "source"))?.Trim() ?? "";
        if (source.Length > 0 && !source.Contains("://", StringComparison.Ordinal) && !Path.IsPathRooted(source) &&
            _workspace?.ProjectRoot is { } root)
        {
            var asset = Path.Combine(root, "Assets", source);
            if (File.Exists(asset))
                source = asset;
        }

        Control video;
        // A native NSView paints over Avalonia siblings, so an empty player stays a plain black frame:
        // MAUI "Choose a movie below" overlays must remain visible until a source is picked.
        if (source.Length == 0)
            video = new Border { Background = Brushes.Black, MinHeight = 200 };
        else if (OperatingSystem.IsMacOS() && MacOsAvPlayerView.IsAvailable)
        {
            // HOST_PARITY: VideoTransport — status / position / duration events, playState: and seekTo:.
            // Re-renders (status / position ticks) re-parent the same control: NativeControlHost defers
            // native teardown, so the player keeps playing instead of reloading.
            var key = PropAsString(GetProp(node, "videoKey"))?.Trim().TrimStart('#') is { Length: > 0 } vk ? vk : source;
            if (!_videosByKey.TryGetValue(key, out var live))
            {
                live = new LiveVideoControl
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    MinHeight = 200
                };
                _videosByKey[key] = live;
            }
            else
                DetachFromVisualParent(live);

            live.AutoPlay = GetProp(node, "autoPlay") is not { } ap || IsTruthyProp(ap);
            live.TransportControls = GetProp(node, "transportControls") is not { } tc || IsTruthyProp(tc);
            live.IsLooping = GetProp(node, "isLooping") is { } lp && IsTruthyProp(lp);
            live.Source = source;
            live.PlayState = PropAsString(GetProp(node, "playState"));
            live.SeekTo = TryGetDoubleProp(node, "seekTo", out var seek) ? seek : -1;
            var onStatus = GetProp(node, "onStatusChanged") as StBlock;
            var onPosition = GetProp(node, "onPositionChanged") as StBlock;
            var onDuration = GetProp(node, "onDurationChanged") as StBlock;
            live.StatusChanged = onStatus is null ? null : s => EnqueueMvuWork(() => onStatus.Value(new StSymbol(s)));
            live.PositionChanged = onPosition is null ? null : p => EnqueueMvuWork(() => onPosition.Value(p));
            live.DurationChanged = onDuration is null ? null : d => EnqueueMvuWork(() => onDuration.Value(d));
            video = live;
        }
        else
        {
            video = LiveVideoControl.BuildFallback(source);
        }

        if (TryGetDoubleProp(node, "height", out var h) && h > 0)
            video.Height = h;
        if (TryGetDoubleProp(node, "width", out var w) && w > 0)
            video.Width = w;
        return video;
    }

    /// <summary>
    /// HOST_PARITY: TabBarSelectionSlide — MAUI TabbedPage bottom bar; selection pill slides between tabs.
    /// </summary>
    private Control BuildTabBarControl(StWidgetNode node)
    {
        var items = CollectTabBarItems(node);

        var selectedName = PropAsString(GetProp(node, "selectedItem"))?.Trim() ?? "";
        if (selectedName.Length == 0 && items.Count > 0)
            selectedName = TabBarItemName(items[0]);

        var selectedIdx = 0;
        for (var i = 0; i < items.Count; i++)
        {
            if (string.Equals(TabBarItemName(items[i]), selectedName, StringComparison.Ordinal))
            {
                selectedIdx = i;
                break;
            }
        }

        var selectedColor = ParseColor(GetProp(node, "selectedColor")) ?? Color.Parse("#512BD4");
        var unselectedColor = ParseColor(GetProp(node, "unselectedColor")) ?? Color.Parse("#17151F");
        var onSelect = GetProp(node, "onSelect") as StBlock;
        // MAUI TabbedPageDemo IconImageSource: MaterialIcons Circle.
        const string circleGlyph = "\uef4a";
        var iconFont = ResolveWorkspaceFontFamily("MaterialIcons");
        var labelFont = ResolveWorkspaceFontFamily("InterSemiBold")
                        ?? ResolveWorkspaceFontFamily("Inter");

        var bar = new LiveTabBarControl
        {
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        bar.Bind(
            items,
            selectedName,
            selectedColor,
            unselectedColor,
            onSelect,
            circleGlyph,
            _tabBarPrevSelectedIndex,
            iconFont,
            labelFont);
        _tabBarPrevSelectedIndex = selectedIdx;
        return bar;
    }

    private bool TryPatchTabBarInPlace(LiveTabBarControl bar, StWidgetNode next)
    {
        var items = CollectTabBarItems(next);
        var selectedName = PropAsString(GetProp(next, "selectedItem"))?.Trim() ?? "";
        if (selectedName.Length == 0 && items.Count > 0)
            selectedName = TabBarItemName(items[0]);

        var selectedIdx = 0;
        for (var i = 0; i < items.Count; i++)
        {
            if (string.Equals(TabBarItemName(items[i]), selectedName, StringComparison.Ordinal))
            {
                selectedIdx = i;
                break;
            }
        }

        var selectedColor = ParseColor(GetProp(next, "selectedColor")) ?? Color.Parse("#512BD4");
        var unselectedColor = ParseColor(GetProp(next, "unselectedColor")) ?? Color.Parse("#17151F");
        var onSelect = GetProp(next, "onSelect") as StBlock;
        const string circleGlyph = "\uef4a";
        var iconFont = ResolveWorkspaceFontFamily("MaterialIcons");
        var labelFont = ResolveWorkspaceFontFamily("InterSemiBold")
                        ?? ResolveWorkspaceFontFamily("Inter");

        bar.Bind(
            items,
            selectedName,
            selectedColor,
            unselectedColor,
            onSelect,
            circleGlyph,
            _tabBarPrevSelectedIndex,
            iconFont,
            labelFont);
        _tabBarPrevSelectedIndex = selectedIdx;
        return true;
    }

    private static List<object?> CollectTabBarItems(StWidgetNode node)
    {
        var items = new List<object?>();
        var raw = GetProp(node, "items");
        if (raw is IEnumerable<object?> typed)
        {
            items.AddRange(typed);
            return items;
        }

        if (raw is System.Collections.IEnumerable seq && raw is not string)
        {
            foreach (var x in seq)
                items.Add(x);
        }

        return items;
    }

    private static string TabBarItemName(object? item)
    {
        if (item is Dictionary<object, object?> dict)
        {
            foreach (var key in new object[] { new StSymbol("name"), "name", "Name" })
            {
                if (dict.TryGetValue(key, out var v) && v is not null)
                    return v.ToString() ?? "";
            }
        }

        return item?.ToString() ?? "";
    }

    private static Color? ParseColor(object? raw)
    {
        var s = PropAsString(raw)?.Trim();
        if (string.IsNullOrWhiteSpace(s))
            return null;
        try
        {
            return Color.Parse(s.StartsWith('#') ? s : "#" + s);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// HOST_PARITY: EllipseShape — MAUI Ellipse with fill: and/or stroke: (true oval, not Card radius).
    /// </summary>
    private Control BuildEllipseControl(StWidgetNode node)
    {
        var fill = ParseBrush(GetProp(node, "fill") ?? GetProp(node, "backgroundColor"));
        var stroke = ParseBrush(GetProp(node, "stroke") ?? GetProp(node, "borderColor"));
        var thickness = TryGetDoubleProp(node, "strokeThickness", out var st)
            ? st
            : (TryGetDoubleProp(node, "borderThickness", out var bt) ? bt : 0);
        if (fill is null && stroke is null)
            fill = new SolidColorBrush(Color.Parse("#7C5CFF"));
        if (stroke is not null && thickness <= 0)
            thickness = 4;

        var hasW = TryGetDoubleProp(node, "width", out var w);
        var hasH = TryGetDoubleProp(node, "height", out var h);
        var shape = new Avalonia.Controls.Shapes.Ellipse
        {
            Fill = fill,
            Stroke = stroke,
            StrokeThickness = thickness,
            HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Center),
            VerticalAlignment = ResolveVerticalAlignment(node, VerticalAlignment.Center)
        };
        if (hasW) shape.Width = w;
        if (hasH) shape.Height = h;
        return shape;
    }

    private Control BuildPathControl(StWidgetNode node)
    {
        var data = PropAsString(GetProp(node, "data") ?? GetProp(node, "pathData")) ?? "";
        var fill = ParseBrush(GetProp(node, "fill") ?? GetProp(node, "backgroundColor"));
        var strokeRaw = GetProp(node, "stroke") ?? GetProp(node, "pathStroke");
        var stroke = ParseBrush(strokeRaw);
        var thickness = TryGetDoubleProp(node, "strokeThickness", out var st)
            ? st
            : (fill is not null && strokeRaw is null ? 0 : 2.5);
        if (stroke is null && fill is null)
            stroke = new SolidColorBrush(Color.Parse("#EC4899"));
        var hasWidth = TryGetDoubleProp(node, "width", out var width);
        var h = TryGetDoubleProp(node, "height", out var height) ? height : (fill is not null ? 10 : 84);
        var align = ResolveHorizontalAlignment(node, hasWidth ? HorizontalAlignment.Center : HorizontalAlignment.Stretch);
        var stretchFill = !hasWidth || align == HorizontalAlignment.Stretch ||
                          string.Equals(PropAsString(GetProp(node, "stretch")), "fill", StringComparison.OrdinalIgnoreCase);
        Geometry? geo = null;
        if (!string.IsNullOrWhiteSpace(data))
        {
            try { geo = StreamGeometry.Parse(data); }
            catch { /* ignore bad path markup */ }
        }

        var shape = new Avalonia.Controls.Shapes.Path
        {
            Data = geo,
            Fill = fill,
            Stroke = stroke,
            StrokeThickness = thickness,
            // MAUI Path Aspect=Fill (TipCalc torn edge) vs Uniform curves.
            Stretch = stretchFill ? Stretch.Fill : Stretch.Uniform,
            Height = h,
            HorizontalAlignment = align,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (hasWidth)
            shape.Width = width;

        var chrome = new Border
        {
            Height = h,
            Background = Brushes.Transparent,
            HorizontalAlignment = align,
            Child = shape
        };
        if (hasWidth)
            chrome.Width = width;
        return chrome;
    }

    private Control BuildEasingCardControl(StWidgetNode node)
    {
        var title = PropAsString(GetProp(node, "title") ?? GetProp(node, "cardTitle")) ?? "Easing";
        var easing = PropAsString(GetProp(node, "easing") ?? GetProp(node, "easingStyle")) ?? "Linear";
        var pathData = PropAsString(GetProp(node, "pathData") ?? GetProp(node, "data")) ?? "";
        var pathStroke = ParseBrush(GetProp(node, "pathStroke") ?? GetProp(node, "stroke"))
                         ?? new SolidColorBrush(Color.Parse("#EC4899"));
        var w = TryGetDoubleProp(node, "width", out var width) ? width : 140;
        var h = TryGetDoubleProp(node, "height", out var height) ? height : 140;
        var corner = TryGetDoubleProp(node, "cornerRadius", out var cr) ? cr : 16;
        var bg = ParseBrush(GetProp(node, "backgroundColor")) ?? Brushes.White;
        var border = ParseBrush(GetProp(node, "borderColor")) ?? new SolidColorBrush(Color.Parse("#E3E0EC"));
        var borderTh = TryGetDoubleProp(node, "strokeThickness", out var bt) ? bt : 1;
        var onDoubleTap = GetProp(node, "onDoubleTap") as StBlock;

        Geometry? curveGeo = null;
        if (!string.IsNullOrWhiteSpace(pathData))
        {
            try { curveGeo = StreamGeometry.Parse(pathData); }
            catch { /* ignore */ }
        }

        var curve = new Avalonia.Controls.Shapes.Path
        {
            Data = curveGeo,
            Stroke = pathStroke,
            StrokeThickness = 2.5,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        Geometry? axisGeo = null;
        try { axisGeo = StreamGeometry.Parse("M1 0v84h124"); }
        catch { /* ignore */ }
        var axisPath = new Avalonia.Controls.Shapes.Path
        {
            Data = axisGeo,
            Stroke = new SolidColorBrush(Color.Parse("#9CA3AF")),
            StrokeThickness = 1.5,
            Stretch = Stretch.Uniform,
            Opacity = 0.9
        };
        var labelX = new TextBlock
        {
            Text = "x",
            FontSize = 10,
            Margin = new Thickness(8, 0, 0, 0),
            Foreground = new SolidColorBrush(Color.Parse("#9CA3AF"))
        };
        var labelT = new TextBlock
        {
            Text = "t",
            FontSize = 10,
            Margin = new Thickness(0, 0, 0, -10),
            Foreground = new SolidColorBrush(Color.Parse("#9CA3AF")),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        var box = new Border
        {
            Width = 10,
            Height = 10,
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(Color.Parse("#EC4899")),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        var boxTx = new TranslateTransform();
        box.RenderTransform = boxTx;

        var axisGrid = new Grid { Opacity = 0 };
        axisGrid.Children.Add(axisPath);
        axisGrid.Children.Add(labelX);
        axisGrid.Children.Add(labelT);
        axisGrid.Children.Add(box);

        var plot = new Grid { MinHeight = Math.Max(60, h - 48) };
        plot.Children.Add(curve);
        plot.Children.Add(axisGrid);

        var titleLabel = new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeight.Medium,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        };

        var root = new Grid { RowDefinitions = new RowDefinitions("*,40") };
        Grid.SetRow(plot, 0);
        Grid.SetRow(titleLabel, 1);
        root.Children.Add(plot);
        root.Children.Add(titleLabel);

        var card = new Border
        {
            Width = w,
            Height = h,
            Padding = new Thickness(6),
            Margin = new Thickness(4),
            Background = bg,
            BorderBrush = border,
            BorderThickness = new Thickness(borderTh),
            CornerRadius = new CornerRadius(corner),
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            Child = root
        };

        var cancelTap = new CancellationTokenSource();
        var lastTap = DateTime.MinValue;
        card.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) return;
            var now = DateTime.UtcNow;
            if ((now - lastTap).TotalMilliseconds < 320)
            {
                cancelTap.Cancel();
                cancelTap = new CancellationTokenSource();
                lastTap = DateTime.MinValue;
                if (onDoubleTap is not null)
                    EnqueueMvuWork(() => onDoubleTap.Value());
                e.Handled = true;
                return;
            }

            lastTap = now;
            cancelTap.Cancel();
            cancelTap = new CancellationTokenSource();
            var token = cancelTap.Token;
            _ = DebouncedEasingCardTapAsync(axisGrid, boxTx, plot, easing, token);
            e.Handled = true;
        };

        return card;
    }

    private async Task DebouncedEasingCardTapAsync(
        Grid axisGrid,
        TranslateTransform boxTx,
        Grid plot,
        string easing,
        CancellationToken token)
    {
        try
        {
            await Task.Delay(300, token).ConfigureAwait(true);
            if (token.IsCancellationRequested || _isClosed) return;
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (_isClosed) return;
                var show = axisGrid.Opacity < 0.5;
                axisGrid.Opacity = show ? 1 : 0;
                if (!show) return;
                boxTx.Y = 0;
                await Task.Delay(500, token).ConfigureAwait(true);
                if (token.IsCancellationRequested || _isClosed) return;
                var travel = Math.Max(40, plot.Bounds.Height > 1 ? plot.Bounds.Height : 84);
                await AnimateDoubleAsync(1000, rateMs: 16, t =>
                {
                    var eased = ApplyEasing(easing, t);
                    boxTx.Y = -travel * eased;
                }).ConfigureAwait(true);
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Debounced / double-tap cancelled.
        }
        catch
        {
            // Preview chrome must not break MVU.
        }
    }

    private sealed class EasingTrackState
    {
        public Border? Track { get; set; }
        public Border? Box { get; set; }
        public Border? Pacer { get; set; }
        public TranslateTransform? BoxTx { get; set; }
        public int LastPlayEpoch { get; set; } = -1;
        public int LastResetEpoch { get; set; } = -1;
        public CancellationTokenSource? PlayCts { get; set; }
    }

    private readonly Dictionary<string, EasingTrackState> _easingTracks = new(StringComparer.Ordinal);

    private Control BuildEasingTrackControl(StWidgetNode node)
    {
        var h = TryGetDoubleProp(node, "height", out var height) ? height : 80;
        var easing = PropAsString(GetProp(node, "easing")) ?? "Linear";
        var durationMs = (int)Math.Max(1, TryGetDoubleProp(node, "durationMs", out var d) ? d : 2500);
        var rateMs = (int)Math.Max(1, TryGetDoubleProp(node, "rateMs", out var r) ? r : 16);
        var isLoopingRaw = GetProp(node, "isLooping");
        var isLooping = isLoopingRaw is true || (isLoopingRaw is bool loopFlag && loopFlag);
        var playEpoch = (int)(TryGetDoubleProp(node, "playEpoch", out var pe) ? pe : 0);
        var resetEpoch = (int)(TryGetDoubleProp(node, "resetEpoch", out var re) ? re : 0);
        var onDone = GetProp(node, "onDone") as StBlock;
        var trackKey = PropAsString(GetProp(node, "trackKey")) ?? "easingEditor";

        var boxTx = new TranslateTransform();
        var box = new Border
        {
            Width = 60,
            Height = 60,
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.Parse("#EC4899")),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = boxTx
        };
        var pacer = new Border
        {
            Height = h,
            Width = 0,
            Background = new SolidColorBrush(Color.Parse("#33EC4899")),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        var track = new Border
        {
            Height = h,
            Background = new SolidColorBrush(Color.Parse("#F3F0F7")),
            Padding = new Thickness(8),
            ClipToBounds = true,
            Child = new Grid { Children = { pacer, box } }
        };

        if (!_easingTracks.TryGetValue(trackKey, out var state))
        {
            state = new EasingTrackState();
            _easingTracks[trackKey] = state;
        }

        state.Track = track;
        state.Box = box;
        state.Pacer = pacer;
        state.BoxTx = boxTx;

        if (resetEpoch != state.LastResetEpoch)
        {
            state.LastResetEpoch = resetEpoch;
            state.PlayCts?.Cancel();
            boxTx.X = 0;
            pacer.Width = 0;
        }

        if (playEpoch != state.LastPlayEpoch && playEpoch > 0)
        {
            state.LastPlayEpoch = playEpoch;
            state.PlayCts?.Cancel();
            state.PlayCts = new CancellationTokenSource();
            var token = state.PlayCts.Token;
            _ = RunEasingTrackAsync(state, easing, durationMs, rateMs, isLooping, onDone, token);
        }

        return track;
    }

    private async Task RunEasingTrackAsync(
        EasingTrackState state,
        string easing,
        int durationMs,
        int rateMs,
        bool isLooping,
        StBlock? onDone,
        CancellationToken token)
    {
        try
        {
            do
            {
                if (_isClosed || token.IsCancellationRequested) return;
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (state.BoxTx is not null) state.BoxTx.X = 0;
                    if (state.Pacer is not null) state.Pacer.Width = 0;
                });

                var travel = 200.0;
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (state.Track is null || state.Box is null) return;
                    travel = Math.Max(40, state.Track.Bounds.Width - state.Box.Width - 16);
                    if (travel < 40) travel = 200;
                });

                await AnimateDoubleAsync(durationMs, rateMs, t =>
                {
                    if (token.IsCancellationRequested) return;
                    var eased = ApplyEasing(easing, t);
                    if (state.BoxTx is not null) state.BoxTx.X = travel * eased;
                    if (state.Pacer is not null && state.Track is not null)
                        state.Pacer.Width = Math.Max(0, state.Track.Bounds.Width * t);
                }).ConfigureAwait(true);

                if (token.IsCancellationRequested || _isClosed) return;
                if (!isLooping)
                {
                    if (onDone is not null)
                        EnqueueMvuWork(() => onDone.Value());
                    return;
                }
            } while (isLooping && !token.IsCancellationRequested && !_isClosed);
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
        }
    }

    private Control BuildAvatarViewControl(StWidgetNode node)
    {
        var src = ResolveThemedString(PropAsString(GetProp(node, "source") ?? GetProp(node, "imageSource")) ?? "");
        var text = PropAsString(GetProp(node, "text")) ?? "";
        var w = TryGetDoubleProp(node, "width", out var width) ? width : 128;
        var h = TryGetDoubleProp(node, "height", out var height) ? height : 128;
        var borderWidth = TryGetDoubleProp(node, "borderWidth", out var bw) ? Math.Max(0, bw) : 2;
        var contentPad = TryGetDoubleProp(node, "padding", out var pad) ? Math.Max(0, pad) : 0;
        var corners = ParseCornerRadiusProp(GetProp(node, "cornerRadius"), fallback: 32);
        var fill = ParseAvatarFillBrush(node) ?? Brushes.Transparent;
        var hasGradientStroke =
            !string.IsNullOrWhiteSpace(PropAsString(GetProp(node, "borderBrushStart") ?? GetProp(node, "strokeStart"))) &&
            !string.IsNullOrWhiteSpace(PropAsString(GetProp(node, "borderBrushEnd") ?? GetProp(node, "strokeEnd")));
        // Gradient samples (Gravatar) need a visible ring; solid BorderWidth=0 must stay zero.
        if (hasGradientStroke && borderWidth > 0 && borderWidth < 3)
            borderWidth = 3;
        var stroke = ParseAvatarStrokeBrush(node, hasGradientStroke);
        var innerCorners = new Avalonia.CornerRadius(
            Math.Max(0, corners.TopLeft - borderWidth),
            Math.Max(0, corners.TopRight - borderWidth),
            Math.Max(0, corners.BottomRight - borderWidth),
            Math.Max(0, corners.BottomLeft - borderWidth));

        Control BuildInitials()
        {
            var fontSize = TryGetDoubleProp(node, "fontSize", out var fs) ? fs : 14;
            var bold = IsTruthyProp(GetProp(node, "bold"));
            var italic = IsTruthyProp(GetProp(node, "italic"));
            return new TextBlock
            {
                Text = text,
                FontSize = fontSize,
                FontWeight = bold ? FontWeight.Bold : FontWeight.Normal,
                FontStyle = italic ? FontStyle.Italic : FontStyle.Normal,
                Foreground = ParseBrush(GetProp(node, "textColor") ?? GetProp(node, "foregroundColor") ?? GetProp(node, "color"))
                             ?? Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                // Keep initials on one line inside tight circles (avoid vertical "A\nv\na…").
                TextWrapping = TextWrapping.NoWrap
            };
        }

        Control content;
        if (!string.IsNullOrWhiteSpace(src))
        {
            var bmp = TryResolveBitmap(src);
            // Pending remote / missing local → show initials (MAUI AvatarView), not a filename stub.
            content = bmp is null
                ? BuildInitials()
                : new Avalonia.Controls.Image
                {
                    Source = bmp,
                    Stretch = Stretch.UniformToFill,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
        }
        else
        {
            content = BuildInitials();
        }

        // Only parent `content` once. Gradient stroke uses an outer ring + inner fill;
        // solid stroke puts content directly on the bordered surface.
        Control avatar;
        if (hasGradientStroke)
        {
            avatar = new Border
            {
                Width = w,
                Height = h,
                CornerRadius = corners,
                Background = stroke,
                ClipToBounds = true,
                Padding = new Avalonia.Thickness(borderWidth),
                HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Center),
                Child = new Border
                {
                    CornerRadius = innerCorners,
                    ClipToBounds = true,
                    Background = fill,
                    Padding = contentPad > 0 ? new Avalonia.Thickness(contentPad) : new Avalonia.Thickness(0),
                    Child = content
                }
            };
        }
        else
        {
            avatar = new Border
            {
                Width = w,
                Height = h,
                CornerRadius = corners,
                Background = fill,
                BorderBrush = stroke,
                BorderThickness = new Avalonia.Thickness(borderWidth),
                ClipToBounds = true,
                Padding = contentPad > 0 ? new Avalonia.Thickness(contentPad) : new Avalonia.Thickness(0),
                HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Center),
                Child = content
            };
        }

        // MAUI StrokeShape="Polyline …" → clip avatar to polygon (Rating stars / Shapes).
        var strokeShape = PropAsString(GetProp(node, "strokeShape") ?? GetProp(node, "StrokeShape"));
        Geometry? shapeClip = null;
        if (TryBuildPolylineGeometry(strokeShape, out var polyClip))
            shapeClip = polyClip;

        // MAUI AvatarView.Clip RectangleGeometry → left half only; keep full layout width (Grid cell).
        if (TryGetDoubleProp(node, "clipWidth", out var clipW) && clipW > 0 && clipW < w)
        {
            var half = new RectangleGeometry(new Rect(0, 0, clipW, h));
            shapeClip = shapeClip is null
                ? half
                : new CombinedGeometry(GeometryCombineMode.Intersect, shapeClip, half);
        }

        if (shapeClip is not null && avatar is Border clipBorder)
            clipBorder.Clip = shapeClip;

        // MAUI Shadow: outer shell so ClipToBounds on the face does not eat the drop shadow.
        if (TryBuildAvatarBoxShadow(node, out var boxShadow) && avatar is Border face)
        {
            face.Width = w;
            face.Height = h;
            face.HorizontalAlignment = HorizontalAlignment.Stretch;
            face.VerticalAlignment = VerticalAlignment.Stretch;
            avatar = new Border
            {
                Width = w,
                Height = h,
                Background = Brushes.Transparent,
                CornerRadius = corners,
                BoxShadow = boxShadow,
                ClipToBounds = false,
                HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Center),
                Child = face
            };
        }

        // MAUI Rotation (AvatarViewShadows rotated pointer).
        if (TryGetDoubleProp(node, "rotation", out var degrees) && Math.Abs(degrees) > 0.01)
        {
            avatar.RenderTransformOrigin = new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
            avatar.RenderTransform = new RotateTransform(degrees);
        }

        return avatar;
    }

    private bool TryBuildAvatarBoxShadow(StWidgetNode node, out BoxShadows shadows)
    {
        shadows = default;
        var colorRaw = PropAsString(
            GetProp(node, "shadowColor") ?? GetProp(node, "ssShadowBrush") ?? GetProp(node, "shadowBrush"));
        var hasRadius = TryGetDoubleProp(node, "shadowRadius", out var radius) ||
                        TryGetDoubleProp(node, "ssShadowRadius", out radius);
        var hasOpacity = TryGetDoubleProp(node, "shadowOpacity", out var opacity) ||
                         TryGetDoubleProp(node, "ssShadowOpacity", out opacity);
        var offsetRaw = PropAsString(GetProp(node, "shadowOffset") ?? GetProp(node, "ssShadowOffset"));
        var hasOffsetX = TryGetDoubleProp(node, "shadowOffsetX", out var ox);
        var hasOffsetY = TryGetDoubleProp(node, "shadowOffsetY", out var oy);
        if (string.IsNullOrWhiteSpace(colorRaw) && !hasRadius && !hasOpacity &&
            string.IsNullOrWhiteSpace(offsetRaw) && !hasOffsetX && !hasOffsetY)
            return false;

        if (!hasRadius) radius = 10;
        if (!hasOpacity) opacity = 0.5;
        if (!string.IsNullOrWhiteSpace(offsetRaw))
        {
            var parts = offsetRaw.Split(new[] { ',', ' ' },
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 &&
                double.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var px) &&
                double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var py))
            {
                ox = px;
                oy = py;
                hasOffsetX = hasOffsetY = true;
            }
        }
        if (!hasOffsetX) ox = 10;
        if (!hasOffsetY) oy = 10;

        var baseColor = Colors.Black;
        if (!string.IsNullOrWhiteSpace(colorRaw) && ParseBrush(colorRaw) is SolidColorBrush scb)
            baseColor = scb.Color;
        var alpha = (byte)Math.Clamp((int)Math.Round(Math.Clamp(opacity, 0, 1) * baseColor.A), 0, 255);
        var shadowColor = Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B);
        shadows = new BoxShadows(new BoxShadow
        {
            OffsetX = ox,
            OffsetY = oy,
            Blur = Math.Max(0, radius),
            Spread = 0,
            Color = shadowColor
        });
        return true;
    }

    /// <summary>
    /// Parse MAUI <c>StrokeShape="Polyline x,y …"</c> into an Avalonia clip geometry.
    /// </summary>
    private static bool TryBuildPolylineGeometry(string? raw, out Geometry? geometry)
    {
        geometry = null;
        if (string.IsNullOrWhiteSpace(raw))
            return false;
        raw = raw.Trim().Trim('\'', '"');
        const string prefix = "Polyline";
        if (!raw.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return false;
        var body = raw[prefix.Length..].Trim();
        var tokens = body.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length < 4 || tokens.Length % 2 != 0)
            return false;
        var points = new List<Avalonia.Point>(tokens.Length / 2);
        for (var i = 0; i + 1 < tokens.Length; i += 2)
        {
            if (!double.TryParse(tokens[i], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var x) ||
                !double.TryParse(tokens[i + 1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var y))
                return false;
            points.Add(new Avalonia.Point(x, y));
        }

        if (points.Count < 3)
            return false;

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(points[0], isFilled: true);
            for (var i = 1; i < points.Count; i++)
                ctx.LineTo(points[i]);
            ctx.EndFigure(isClosed: true);
        }

        geometry = geo;
        return true;
    }

    private IBrush? ParseCardBackgroundBrush(StWidgetNode node)
    {
        var start = PropAsString(GetProp(node, "backgroundBrushStart") ?? GetProp(node, "fillStart"));
        var end = PropAsString(GetProp(node, "backgroundBrushEnd") ?? GetProp(node, "fillEnd"));
        if (!string.IsNullOrWhiteSpace(start) && !string.IsNullOrWhiteSpace(end) &&
            ParseBrush(start) is SolidColorBrush startBrush &&
            ParseBrush(end) is SolidColorBrush endBrush)
        {
            var kind = PropAsString(GetProp(node, "fillKind") ?? GetProp(node, "backgroundBrushKind"))
                ?.TrimStart('#');
            // MAUI RadialGradientBrush StageGlow — soft pink fade behind demo subjects.
            if (string.Equals(kind, "radial", StringComparison.OrdinalIgnoreCase))
            {
                return new RadialGradientBrush
                {
                    Center = new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative),
                    GradientOrigin = new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative),
                    RadiusX = new Avalonia.RelativeScalar(0.5, Avalonia.RelativeUnit.Relative),
                    RadiusY = new Avalonia.RelativeScalar(0.5, Avalonia.RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(startBrush.Color, 0),
                        new GradientStop(endBrush.Color, 1.0)
                    }
                };
            }

            // MAUI Animations / ControlGallery hero: diagonal purple→blue (StartPoint 0,0 → EndPoint 1,1).
            var stops = new GradientStops { new GradientStop(startBrush.Color, 0) };
            var mid = PropAsString(GetProp(node, "backgroundBrushMid") ?? GetProp(node, "fillMid"));
            if (!string.IsNullOrWhiteSpace(mid) && ParseBrush(mid) is SolidColorBrush midBrush)
                stops.Add(new GradientStop(midBrush.Color, 0.55));
            stops.Add(new GradientStop(endBrush.Color, 1.0));
            return new LinearGradientBrush
            {
                StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
                EndPoint = new Avalonia.RelativePoint(1, 1, Avalonia.RelativeUnit.Relative),
                GradientStops = stops
            };
        }

        return ParseBrush(GetProp(node, "backgroundColor"));
    }

    private IBrush? ParseAvatarFillBrush(StWidgetNode node)
    {
        var start = PropAsString(GetProp(node, "backgroundBrushStart") ?? GetProp(node, "fillStart"));
        var end = PropAsString(GetProp(node, "backgroundBrushEnd") ?? GetProp(node, "fillEnd"));
        if (!string.IsNullOrWhiteSpace(start) && !string.IsNullOrWhiteSpace(end) &&
            ParseBrush(start) is SolidColorBrush startBrush &&
            ParseBrush(end) is SolidColorBrush endBrush)
        {
            return new LinearGradientBrush
            {
                StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
                EndPoint = new Avalonia.RelativePoint(0, 1, Avalonia.RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(startBrush.Color, 0.1),
                    new GradientStop(endBrush.Color, 1.0)
                }
            };
        }

        return ParseBrush(GetProp(node, "backgroundColor"));
    }

    private IBrush ParseAvatarStrokeBrush(StWidgetNode node, bool preferGradient = false)
    {
        var start = PropAsString(GetProp(node, "borderBrushStart") ?? GetProp(node, "strokeStart"));
        var end = PropAsString(GetProp(node, "borderBrushEnd") ?? GetProp(node, "strokeEnd"));
        if ((preferGradient || (!string.IsNullOrWhiteSpace(start) && !string.IsNullOrWhiteSpace(end))) &&
            !string.IsNullOrWhiteSpace(start) && !string.IsNullOrWhiteSpace(end) &&
            ParseBrush(start) is SolidColorBrush startBrush &&
            ParseBrush(end) is SolidColorBrush endBrush)
        {
            return new LinearGradientBrush
            {
                StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
                EndPoint = new Avalonia.RelativePoint(0, 1, Avalonia.RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(startBrush.Color, 0.1),
                    new GradientStop(endBrush.Color, 1.0)
                }
            };
        }

        return ParseBrush(GetProp(node, "borderColor") ?? GetProp(node, "stroke"))
               ?? new SolidColorBrush(Color.Parse("#2196F3"));
    }

    private static bool IsTruthyProp(object? raw)
    {
        if (raw is null) return false;
        if (raw is bool b) return b;
        var s = raw is StSymbol sym ? sym.Name : raw.ToString();
        return string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)
               || string.Equals(s, "yes", StringComparison.OrdinalIgnoreCase)
               || s == "1";
    }

    private static Avalonia.CornerRadius ParseCornerRadiusProp(object? raw, double fallback)
    {
        if (raw is null)
            return new Avalonia.CornerRadius(fallback);
        if (raw is double or float or int or long or decimal)
            return new Avalonia.CornerRadius(Math.Max(0, Convert.ToDouble(raw)));
        var s = raw is StSymbol sym ? sym.Name : raw.ToString() ?? "";
        s = s.Trim().Trim('\'', '"');
        if (string.IsNullOrWhiteSpace(s))
            return new Avalonia.CornerRadius(fallback);
        // Accept "32,0,0,32", "32, 0, 0, 32", or space-separated.
        var parts = s.Split(new[] { ',', ' ' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1 && double.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var uniform))
            // Avalonia CornerRadius is non-negative; MAUI exotic samples use negatives → clamp.
            return new Avalonia.CornerRadius(Math.Max(0, uniform));
        if (parts.Length >= 4 &&
            double.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tl) &&
            double.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tr) &&
            double.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var bl) &&
            double.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var br))
        {
            // HOST_PARITY: BorderAsymmetricCornerRadius
            // MAUI CornerRadius / RoundRectangle string is TL,TR,BL,BR.
            // Avalonia CornerRadius ctor is TL,TR,BR,BL — swap the bottom pair.
            return new Avalonia.CornerRadius(Math.Max(0, tl), Math.Max(0, tr), Math.Max(0, br), Math.Max(0, bl));
        }

        return new Avalonia.CornerRadius(fallback);
    }

    private Control BuildImageControl(StWidgetNode node)
    {
        var src = ResolveThemedString(PropAsString(GetProp(node, "source")) ?? "");
        var pressedSrc = ResolveThemedString(PropAsString(GetProp(node, "pressedSource")) ?? "");
        var aspect = (PropAsString(GetProp(node, "aspect")) ?? "").Trim().TrimStart('#').ToLowerInvariant();
        var fill = aspect is "fill" or "aspectfill";
        // HOST_PARITY: ImageAspectFit — MAUI AspectFit fills the layout cell and letterboxes the bitmap.
        var aspectFit = HasFlag(node, "aspectFit") || aspect is "fit" or "aspectfit";
        var hasWidth = TryGetDoubleProp(node, "width", out var width);
        var hasHeight = TryGetDoubleProp(node, "height", out var height);
        // aspect: #fill is MAUI AspectFill: stretch to the parent and crop, instead of a 56px thumbnail.
        // Height-only (MAUI ImageButton HeightRequest=160): keep width free so Uniform scales by aspect.
        // HOST_PARITY: ImageHeightOnlyAspect
        var fitParent = aspectFit && !hasWidth && !hasHeight;
        var w = hasWidth ? width : (fill || hasHeight || fitParent ? double.NaN : 56);
        var h = hasHeight ? height : (fill || hasWidth || fitParent ? double.NaN : 56);
        var tint = ParseBrush(GetProp(node, "tintColor") ?? GetProp(node, "color"));
        var visual = BuildImageVisual(src, w, h, tint, fill);
        visual.HorizontalAlignment = (fill || fitParent) && !hasWidth
            ? HorizontalAlignment.Stretch
            : ResolveHorizontalAlignment(node, HorizontalAlignment.Center);
        visual.VerticalAlignment = fitParent && !hasHeight
            ? VerticalAlignment.Stretch
            : VerticalAlignment.Center;
        ApplyRotation(visual, node);
        StartRotateCycle(visual, node);
        var tap = GetProp(node, "onTap");
        var longPress = GetProp(node, "onLongPress");
        if (tap is null && longPress is null && string.IsNullOrWhiteSpace(pressedSrc))
            return visual;

        Control content = visual;
        Action? showPressed = null;
        Action? showIdle = null;
        if (!string.IsNullOrWhiteSpace(pressedSrc))
        {
            // Keep both images mounted and toggle Opacity. Swapping Border.Child on press
            // raises PointerExited and immediately snaps back to idle (no "pressed down" look).
            var idleVisual = visual;
            var pressedVisual = BuildImageVisual(pressedSrc!, w, h, tint, fill);
            pressedVisual.Opacity = 0;
            idleVisual.Opacity = 1;
            var layer = new Grid
            {
                Width = w,
                Height = h,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            layer.Children.Add(idleVisual);
            layer.Children.Add(pressedVisual);
            content = layer;
            showPressed = () =>
            {
                idleVisual.Opacity = 0;
                pressedVisual.Opacity = 1;
            };
            showIdle = () =>
            {
                pressedVisual.Opacity = 0;
                idleVisual.Opacity = 1;
            };
        }

        var hit = new Border
        {
            Background = Brushes.Transparent,
            Child = content,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            HorizontalAlignment = (fill || fitParent) && !hasWidth ? HorizontalAlignment.Stretch : HorizontalAlignment.Center,
            VerticalAlignment = fitParent && !hasHeight ? VerticalAlignment.Stretch : VerticalAlignment.Center
        };
        if (!double.IsNaN(w)) hit.Width = w;
        if (!double.IsNaN(h)) hit.Height = h;

        if (showPressed is not null && showIdle is not null)
        {
            var pressed = false;
            hit.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
            {
                var pt = e.GetCurrentPoint(hit);
                if (!pt.Properties.IsLeftButtonPressed &&
                    e.Pointer.Type != PointerType.Touch &&
                    e.Pointer.Type != PointerType.Pen)
                    return;
                pressed = true;
                e.Pointer.Capture(hit);
                showPressed();
            }, RoutingStrategies.Tunnel, handledEventsToo: true);
            hit.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
            {
                if (!pressed) return;
                pressed = false;
                e.Pointer.Capture(null);
                showIdle();
            }, RoutingStrategies.Tunnel, handledEventsToo: true);
            hit.PointerCaptureLost += (_, _) =>
            {
                if (!pressed) return;
                pressed = false;
                showIdle();
            };
        }

        // Image touch targets keep a transparent fill (no list-row gray hover).
        WireMvuSelectableChrome(
            hit,
            idleBackground: Brushes.Transparent,
            hoverBackground: Brushes.Transparent,
            onTap: tap,
            animateOnTap: GetProp(node, "animateOnTap"),
            onLongPress: longPress);
        return hit;
    }

    /// <summary>
    /// Wrap a stack in a Border when TouchBehavior-style props are present so the entire
    /// layout receives taps / long-press / animateOnTap (MAUI HorizontalStackLayout.Behaviors).
    /// </summary>
    private Control MaybeWrapStackWithTouchChrome(StWidgetNode node, StackPanel sp, bool isVertical)
    {
        var tap = GetProp(node, "onTap");
        var longPress = GetProp(node, "onLongPress");
        var anim = GetProp(node, "animateOnTap");
        var bg = ParseBrush(GetProp(node, "backgroundColor"));
        var hoveredBg = ParseBrush(GetProp(node, "hoveredBackgroundColor"));
        var hoveredScale = GetDoubleProp(node, "hoveredScale", 1.0);
        var pressedBg = ParseBrush(GetProp(node, "pressedBackgroundColor"));
        var pressedRotation = GetDoubleProp(node, "pressedRotation", 0);
        var hasHoverChrome = hoveredBg is not null || Math.Abs(hoveredScale - 1.0) > 0.001;
        var hasPressChrome = pressedBg is not null || Math.Abs(pressedRotation) > 0.001;
        var hasPadding = TryParseThickness(GetProp(node, "padding"), out var paddingTh);
        if (!hasPadding && TryGetDoubleProp(node, "padding", out var padding))
        {
            paddingTh = new Avalonia.Thickness(padding);
            hasPadding = true;
        }
        if (tap is null && longPress is null && anim is null && bg is null && !hasPadding && !hasHoverChrome && !hasPressChrome)
            return sp;

        if (tap is null && longPress is null && anim is null && !hasHoverChrome && !hasPressChrome)
            return sp; // plain bg/padding still handled by post-switch box wrap

        var idle = bg ?? Brushes.Transparent;
        var hover = hoveredBg ?? idle;
        var border = new Border
        {
            Background = idle,
            Child = sp,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            HorizontalAlignment = isVertical
                ? ResolveHorizontalAlignment(node, HorizontalAlignment.Stretch)
                : ResolveHorizontalAlignment(node, HorizontalAlignment.Center),
            VerticalAlignment = VerticalAlignment.Center
        };
        if (hasPadding)
            border.Padding = paddingTh;

        WireMvuSelectableChrome(
            border,
            idleBackground: idle,
            hoverBackground: hover,
            onTap: tap,
            animateOnTap: anim,
            onLongPress: longPress,
            hoveredScale: hoveredScale,
            pressedBackground: ParseBrush(GetProp(node, "pressedBackgroundColor")),
            pressedRotation: GetDoubleProp(node, "pressedRotation", 0),
            pressAnimationMs: (int)GetDoubleProp(node, "pressAnimationMs", 250));
        return border;
    }

    private static HorizontalAlignment ResolveHorizontalAlignment(
        StWidgetNode node,
        HorizontalAlignment fallback)
    {
        // Prefer alignment:; fall back to horizontalAlignment:/hAlign: (ModalLayer / DemoSurface).
        var rawObj = GetProp(node, "alignment")
                     ?? GetProp(node, "horizontalAlignment")
                     ?? GetProp(node, "hAlign");
        var raw = rawObj is StSymbol sym
            ? sym.Name
            : rawObj?.ToString()?.TrimStart('#');
        if (string.IsNullOrWhiteSpace(raw))
            return fallback;
        return raw.ToLowerInvariant() switch
        {
            "leading" or "start" or "left" => HorizontalAlignment.Left,
            "center" => HorizontalAlignment.Center,
            "trailing" or "end" or "right" => HorizontalAlignment.Right,
            "stretch" or "fill" => HorizontalAlignment.Stretch,
            _ => fallback
        };
    }

    private static VerticalAlignment ResolveVerticalAlignment(
        StWidgetNode node,
        VerticalAlignment fallback)
    {
        var raw = GetProp(node, "verticalAlignment") is StSymbol sym
            ? sym.Name
            : (GetProp(node, "verticalAlignment") ?? GetProp(node, "vAlign"))?.ToString()?.TrimStart('#');
        if (string.IsNullOrWhiteSpace(raw))
            return fallback;
        return raw.ToLowerInvariant() switch
        {
            "top" or "start" or "leading" => VerticalAlignment.Top,
            "center" or "middle" => VerticalAlignment.Center,
            "bottom" or "end" or "trailing" => VerticalAlignment.Bottom,
            "stretch" or "fill" => VerticalAlignment.Stretch,
            _ => fallback
        };
    }

    /// <summary>
    /// MAUI Border inside DemoSurface: HorizontalOptions/VerticalOptions must pack the child
    /// (ControlGallery Border demo). Do not force Stretch when alignment: is set.
    /// </summary>
    private static void ApplyCardChildAlignment(StWidgetNode only, Control cardContent)
    {
        var hasWidth = TryGetDoubleProp(only, "width", out _);
        var hasHeight = TryGetDoubleProp(only, "height", out _);
        var hasAlign = GetProp(only, "alignment") is not null ||
                       GetProp(only, "horizontalAlignment") is not null ||
                       GetProp(only, "hAlign") is not null;
        var hasVAlign = GetProp(only, "verticalAlignment") is not null || GetProp(only, "vAlign") is not null;

        // MAUI ArtworkBackdrop centers emoji Images; honor alignment:/horizontalAlignment:#center
        // even when width: is set (otherwise sized children pack left).
        if (hasAlign)
            cardContent.HorizontalAlignment = ResolveHorizontalAlignment(only, HorizontalAlignment.Center);
        else if (hasWidth)
            cardContent.HorizontalAlignment = HorizontalAlignment.Left;
        else
            cardContent.HorizontalAlignment = HorizontalAlignment.Stretch;

        if (hasVAlign)
            cardContent.VerticalAlignment = ResolveVerticalAlignment(only, VerticalAlignment.Center);
        else if (hasHeight && hasAlign)
            cardContent.VerticalAlignment = VerticalAlignment.Center;
        else if (!hasHeight)
            cardContent.VerticalAlignment = VerticalAlignment.Stretch;
    }

    /// <summary>
    /// MAUI DockLayout Left/Right children fill the remaining height by default.
    /// Form rows can opt into <c>alignment: #center</c> so a docked label sits mid-field.
    /// </summary>
    private static VerticalAlignment ResolveDockSideVerticalAlignment(StWidgetNode node)
    {
        var raw = GetProp(node, "alignment") is StSymbol sym
            ? sym.Name
            : GetProp(node, "alignment")?.ToString()?.TrimStart('#');
        if (string.IsNullOrWhiteSpace(raw))
            return VerticalAlignment.Stretch;
        return raw.ToLowerInvariant() switch
        {
            "top" or "start" => VerticalAlignment.Top,
            "center" or "middle" => VerticalAlignment.Center,
            "bottom" or "end" => VerticalAlignment.Bottom,
            "stretch" or "fill" => VerticalAlignment.Stretch,
            // Horizontal-only alignments (#left/#right) still stretch vertically in a dock column.
            _ => VerticalAlignment.Stretch
        };
    }

    private Control BuildButtonFontIcon(string source, double width, double height, IBrush? foreground)
    {
        var spec = source["fonticon:".Length..];
        var bar = spec.LastIndexOf('|');
        var glyph = bar >= 0 ? spec[..bar] : spec;
        var color = bar >= 0 ? spec[(bar + 1)..] : null;
        var label = new TextBlock
        {
            Text = glyph,
            FontSize = height > 0 ? height : 20,
            Width = width > 0 ? width : double.NaN,
            Height = height > 0 ? height : double.NaN,
            Foreground = ParseBrush(color) ?? foreground ?? Brushes.Black,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        if (ResolveWorkspaceFontFamily("MaterialIcons") is { } iconFont)
            label.FontFamily = iconFont;
        return label;
    }

    private Control BuildImageVisual(string source, double width, double height, IBrush? tint, bool fill = false)
    {
        var bmp = TryResolveBitmap(source);
        var stretch = fill ? Stretch.UniformToFill : Stretch.Uniform;
        if (bmp is null)
        {
            var placeholder = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#E5E5EA")),
                CornerRadius = new Avalonia.CornerRadius(6),
                ClipToBounds = true,
                Child = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(source) ? "[Image]" : Path.GetFileName(source.Split('?')[0]),
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.Parse("#8E8E93")),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center
                }
            };
            if (!double.IsNaN(width)) placeholder.Width = width;
            if (!double.IsNaN(height)) placeholder.Height = height;
            return placeholder;
        }

        if (tint is null || IsTransparentBrush(tint))
        {
            var image = new Avalonia.Controls.Image
            {
                Source = bmp,
                Stretch = stretch
            };
            if (!double.IsNaN(width)) image.Width = width;
            if (!double.IsNaN(height)) image.Height = height;
            return image;
        }

        // Solid tint via OpacityMask — matches IconTintColorBehavior for monochrome icons.
        var tinted = new Avalonia.Controls.Shapes.Rectangle
        {
            Fill = tint,
            OpacityMask = new ImageBrush(bmp)
            {
                Stretch = stretch,
                AlignmentX = Avalonia.Media.AlignmentX.Center,
                AlignmentY = Avalonia.Media.AlignmentY.Center
            }
        };
        if (!double.IsNaN(width)) tinted.Width = width;
        if (!double.IsNaN(height)) tinted.Height = height;
        return tinted;
    }

    private Bitmap? TryResolveBitmap(string source)
    {
        if (string.IsNullOrWhiteSpace(source))
            return null;
        source = source.Trim().Trim('\'', '"');
        if (source.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) &&
            source.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return null; // MAUI also skips remote SVG on Mac Catalyst.

        if (ImageCache.TryGetValue(source, out var cached))
            return cached;

        try
        {
            if (TryDecodeDataImage(source, out var dataBmp))
            {
                ImageCache[source] = dataBmp;
                return dataBmp;
            }

            if (Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                // Prefer a bundled Assets leaf (campus.jpg for aka.ms/campus.jpg) so Live
                // shows immediately without waiting on the network / redirect.
                var remoteLeaf = Path.GetFileName(uri.LocalPath);
                if (!string.IsNullOrWhiteSpace(remoteLeaf) &&
                    TryLoadLocalBitmap(remoteLeaf, out var localBmp))
                {
                    ImageCache[source] = localBmp;
                    return localBmp;
                }

                _ = PrefetchRemoteImageAsync(source, uri);
                return null;
            }

            if (TryLoadLocalBitmap(source, out var bmp))
            {
                ImageCache[source] = bmp;
                return bmp;
            }

            ImageCache[source] = null;
            return null;
        }
        catch
        {
            ImageCache[source] = null;
            return null;
        }
    }

    /// <summary>
    /// Decode <c>data:image/...;base64,...</c> (TalkDSL stand-in for MAUI byte[] → ImageSource).
    /// </summary>
    private static bool TryDecodeDataImage(string source, out Bitmap? bitmap)
    {
        bitmap = null;
        const string marker = ";base64,";
        if (!source.StartsWith("data:image", StringComparison.OrdinalIgnoreCase))
            return false;
        var idx = source.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return false;
        var b64 = source[(idx + marker.Length)..].Trim();
        if (string.IsNullOrWhiteSpace(b64)) return false;
        try
        {
            var bytes = Convert.FromBase64String(b64);
            using var ms = new MemoryStream(bytes);
            bitmap = new Bitmap(ms);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private bool TryLoadLocalBitmap(string source, out Bitmap? bitmap)
    {
        bitmap = null;
        var path = ResolveLocalImagePath(source);
        if ((path is null || !File.Exists(path)) &&
            source.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            var svgSource = Path.ChangeExtension(source, ".svg");
            path = ResolveLocalImagePath(svgSource);
        }

        if (path is null || !File.Exists(path))
            return false;

        try
        {
            if (path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
            {
                var png = St2Native.Core.Migration.Maui.MauiSvgRaster.ToPng(path);
                if (png is null)
                    return false;
                using var ms = new MemoryStream(png);
                bitmap = new Bitmap(ms);
            }
            else
            {
                bitmap = new Bitmap(path);
            }

            return bitmap is not null;
        }
        catch
        {
            bitmap = null;
            return false;
        }
    }

    private string? ResolveLocalImagePath(string source)
    {
        if (Path.IsPathRooted(source) && File.Exists(source))
            return source;

        // MAUI embedded resource ids: …Resources.Embedded.XCT.png → XCT.png
        var leafMatch = System.Text.RegularExpressions.Regex.Match(
            source,
            @"([A-Za-z0-9_\-]+\.(?:png|jpe?g|gif|webp|bmp))$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var name = leafMatch.Success ? leafMatch.Groups[1].Value : Path.GetFileName(source);
        var root = _workspace.ProjectRoot;
        var candidates = new List<string>
        {
            Path.Combine(root, "Assets", name),
            Path.Combine(root, "Assets", source),
            Path.Combine(root, "Resources", "Images", name),
            Path.Combine(root, "Resources", "Embedded", name),
            Path.Combine(root, "Resources", name),
            Path.Combine(root, name),
            Path.Combine(root, source)
        };

        // MAUI samples nest art under Resources/Images/Emoji/ghost.png — search recursively.
        foreach (var dir in new[]
                 {
                     Path.Combine(root, "Assets"),
                     Path.Combine(root, "Resources", "Images"),
                     Path.Combine(root, "Resources", "Embedded")
                 })
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                var hit = Directory.EnumerateFiles(dir, name, SearchOption.AllDirectories)
                    .FirstOrDefault();
                if (hit is not null)
                    candidates.Insert(0, hit);
            }
            catch
            {
                // ignore IO errors while probing
            }
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    private static HttpClient CreateImageHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        // Prefer JPEG/PNG. Unsplash answers image/avif when it is listed first, and Avalonia cannot decode AVIF
        // (the card then stays a gray filename box). WebP from recipe blogs does decode.
        http.DefaultRequestHeaders.Accept.ParseAdd("image/jpeg,image/png,image/webp,image/*;q=0.8,*/*;q=0.5");
        return http;
    }

    private async Task PrefetchRemoteImageAsync(string key, Uri uri)
    {
        if (!ImageCache.TryAdd(key, null))
            return; // already loading or cached
        byte[] bytes;
        try
        {
            bytes = await ImageHttp.GetByteArrayAsync(uri).ConfigureAwait(false);
        }
        catch
        {
            // Drop the placeholder so a later render can retry. A stored null would stick forever.
            ImageCache.TryRemove(key, out _);
            return;
        }

        // Decode on the UI thread. A bitmap built on the pool often paints blank after the reload.
        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosed)
                return;
            try
            {
                using var ms = new MemoryStream(bytes);
                ImageCache[key] = new Bitmap(ms);
            }
            catch
            {
                ImageCache.TryRemove(key, out _);
                return;
            }

            if (Interlocked.Exchange(ref _imageReloadQueued, 1) == 0)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    Interlocked.Exchange(ref _imageReloadQueued, 0);
                    if (!_isClosed)
                        RenderCurrentModel();
                });
            }
        });
    }

    private static string? PropAsString(object? value)
    {
        if (value is null) return null;
        if (value is StSymbol sym) return sym.Name;
        var s = value.ToString();
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim().Trim('\'', '"');
    }

    private static string FormatStepperValue(double value)
    {
        // Match MAUI Stepper label: trim trailing zeros (1, 0.5, 0.1).
        var rounded = Math.Round(value, 4);
        return rounded.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
    }

    private void ApplyUserAppThemeFromNode(StWidgetNode node)
    {
        var raw = PropAsString(GetProp(node, "userAppTheme"));
        if (string.IsNullOrWhiteSpace(raw))
            return;
        raw = raw.Trim().TrimStart('#');
        if (raw.Equals("dark", StringComparison.OrdinalIgnoreCase) ||
            raw.Equals("true", StringComparison.OrdinalIgnoreCase) ||
            raw.Equals("1", StringComparison.OrdinalIgnoreCase))
            _userAppThemeIsDark = true;
        else if (raw.Equals("light", StringComparison.OrdinalIgnoreCase) ||
                 raw.Equals("false", StringComparison.OrdinalIgnoreCase) ||
                 raw.Equals("0", StringComparison.OrdinalIgnoreCase))
            _userAppThemeIsDark = false;
    }

    private string ResolveThemedString(string raw)
        => AppThemeBindingResolver.ResolveOrSelf(raw, _userAppThemeIsDark);

    private IBrush? ParseBrush(object? value)
    {
        if (value is null) return null;
        var raw = value is StSymbol sym ? sym.Name : value.ToString();
        if (string.IsNullOrWhiteSpace(raw)) return null;
        raw = raw.Trim().Trim('\'', '"');
        if (AppThemeBindingResolver.TryResolve(raw, _userAppThemeIsDark, out var themed))
            raw = themed;
        // Unresolved MAUI markup is not a color — ignore so callers can use defaults.
        if (raw.Contains("AppThemeBinding", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("AppThemeResource", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("StaticResource", StringComparison.OrdinalIgnoreCase) ||
            raw.Contains("DynamicResource", StringComparison.OrdinalIgnoreCase))
            return null;
        if (string.Equals(raw, "transparent", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(raw, "clear", StringComparison.OrdinalIgnoreCase))
            return Brushes.Transparent;
        // Named MAUI / X11 colors used by Toolkit samples.
        if (string.Equals(raw, "LightGreen", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#90EE90"));
        if (string.Equals(raw, "Black", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#000000"));
        if (string.Equals(raw, "White", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#FFFFFF"));
        if (string.Equals(raw, "Red", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#FF0000"));
        if (string.Equals(raw, "Blue", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#0000FF"));
        if (string.Equals(raw, "Green", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#008000"));
        if (string.Equals(raw, "Purple", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#800080"));
        if (string.Equals(raw, "Orange", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#FFA500"));
        if (string.Equals(raw, "Gold", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#FFD700"));
        if (string.Equals(raw, "Yellow", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#FFFF00"));
        if (string.Equals(raw, "Pink", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#FFC0CB"));
        if (string.Equals(raw, "Gray", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(raw, "Grey", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#808080"));
        if (string.Equals(raw, "Silver", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#C0C0C0"));
        if (string.Equals(raw, "Brown", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#A52A2A"));
        if (string.Equals(raw, "Teal", StringComparison.OrdinalIgnoreCase))
            return new SolidColorBrush(Color.Parse("#008080"));
        if (Color.TryParse(raw, out var color))
            return new SolidColorBrush(color);
        if (!raw.StartsWith('#') && Color.TryParse("#" + raw, out color))
            return new SolidColorBrush(color);
        return null;
    }

    private static bool IsTransparentBrush(IBrush brush)
        => brush is SolidColorBrush scb && scb.Color.A < 8;

    private static bool IsNearWhite(Color color)
        => color.A > 200 && color.R > 240 && color.G > 240 && color.B > 240;

    /// <summary>
    /// Mutable pin so in-place MVU chrome updates (Property trigger amber, etc.) stick
    /// when Fluent reasserts Background on pointer/focus.
    /// </summary>
    private sealed class TextFieldSurfaceHolder
    {
        public IBrush Surface;
        public TextFieldSurfaceHolder(IBrush surface) => Surface = surface;
    }

    private static readonly ConditionalWeakTable<TextBox, TextFieldSurfaceHolder> TextFieldSurfacePins = new();

    /// <summary>
    /// Fluent TextBox ControlTheme swaps Background on :pointerover/:focus (Dark → near-black).
    /// Re-assert the TalkDSL surface only — no Nesting() styles (those throw without a parent selector).
    /// </summary>
    private static void PinTextFieldSurface(TextBox tb, IBrush surface)
    {
        if (!TextFieldSurfacePins.TryGetValue(tb, out var holder))
        {
            holder = new TextFieldSurfaceHolder(surface);
            TextFieldSurfacePins.Add(tb, holder);
            void Reassert(object? _, EventArgs __)
            {
                if (TextFieldSurfacePins.TryGetValue(tb, out var pinned))
                    tb.Background = pinned.Surface;
            }
            tb.PointerEntered += Reassert;
            tb.PointerExited += Reassert;
            tb.GotFocus += Reassert;
            tb.LostFocus += Reassert;
        }
        else
        {
            holder.Surface = surface;
        }

        tb.Background = surface;
    }

    private void CaptureFocusedTextField()
    {
        // Keep a pending SetFocus hop across an MVU rebuild.
        if (_forceFocusKey is not null)
            return;
        _retainTextFocusKey = null;
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focused is not TextBox tb || tb.Tag is not string key || string.IsNullOrEmpty(key))
            return;
        _retainTextFocusKey = key;
        _retainTextCaret = tb.CaretIndex;
        _retainTextSelStart = tb.SelectionStart;
        _retainTextSelEnd = tb.SelectionEnd;
    }

    /// <summary>
    /// Keep a mounted <see cref="TextBox"/> across MVU diffs. Bound <c>text:</c> is
    /// applied only when the field is not focused so typing is not overwritten.
    /// HOST_PARITY: SearchBarTextFieldInPlacePatch — unwrap Border→Grid SearchBar chrome
    /// so each keystroke does not replace the editor (focus loss).
    /// HOST_PARITY: TextFieldFocusChromeInPlacePatch — always sync backgroundColor:/foreground
    /// /placeholder while focused so Property triggers (amber fill) apply without remount.
    /// </summary>
    private bool TryPatchTextFieldInPlace(Control control, StWidgetNode next)
    {
        var tb = FindMountedTextBox(control);
        if (tb is null)
            return false;
        RegisterTextFieldFocusKey(tb, next);
        // Focus-driven triggers change chrome without remounting; update even while focused.
        ApplyTextFieldChromeFromNode(tb, next);
        if (tb.IsFocused)
            return true;
        var incoming = GetProp(next, "text")?.ToString() ?? "";
        if (!string.Equals(tb.Text ?? "", incoming, StringComparison.Ordinal))
            tb.Text = incoming;
        return true;
    }

    /// <summary>Apply TextField fill/ink/placeholder from the latest widget node (in-place diff).</summary>
    private void ApplyTextFieldChromeFromNode(TextBox tb, StWidgetNode node)
        => WireTextFieldPropertyTriggerChrome(tb, node, wireFocusHandlers: false);

    /// <summary>
    /// MAUI Entry Trigger Property=IsFocused: host applies focusBackgroundColor: /
    /// focusForegroundColor: / focusPlaceholderColor: (and focusBorderColor:) while focused.
    /// HOST_PARITY: TextFieldPropertyTrigger
    /// </summary>
    private void WireTextFieldPropertyTriggerChrome(TextBox tb, StWidgetNode node, bool wireFocusHandlers)
    {
        var bg = ParseBrush(GetProp(node, "backgroundColor"));
        IBrush idleSurface = bg is null || IsTransparentBrush(bg)
            ? new SolidColorBrush(Color.Parse("#FFFFFF"))
            : bg;
        var focusSurface = ParseBrush(GetProp(node, "focusBackgroundColor"));
        var idleFg = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"))
                     ?? new SolidColorBrush(Color.Parse("#1C1C1E"));
        var focusFg = ParseBrush(GetProp(node, "focusForegroundColor"));
        var idlePh = ParseBrush(GetProp(node, "placeholderColor"));
        var focusPh = ParseBrush(GetProp(node, "focusPlaceholderColor"));

        var idleBorder = ParseBrush(GetProp(node, "borderColor") ?? GetProp(node, "stroke"));
        var focusBorder = ParseBrush(GetProp(node, "focusBorderColor"));
        var idleBorderless = idleBorder is null || IsTransparentBrush(idleBorder);
        idleBorder ??= Brushes.Transparent;
        focusBorder ??= idleBorderless
            ? new SolidColorBrush(Color.Parse("#1C1C1E"))
            : new SolidColorBrush(Color.Parse("#007AFF"));
        var idleThickness = TryGetDoubleProp(node, "borderThickness", out var fieldBt)
            ? fieldBt
            : (idleBorderless ? 0 : 1);
        var focusThickness = idleBorderless ? Math.Max(1, idleThickness) : Math.Max(2, idleThickness);
        var isSearchBar = HasFlag(node, "searchBar");

        var isNewState = !TextFieldChromeStates.TryGetValue(tb, out var state);
        if (state is null)
        {
            state = new TextFieldChromeState();
            TextFieldChromeStates.Add(tb, state);
        }
        // Trigger EnterActions/ExitActions (animateOnFocus:/animateOnBlur: colorTo) own the fill
        // after mount; focus events and in-place patches must not snap it back to idle.
        state.AnimationOwnsSurface =
            AnimSpecHasBackground(GetProp(node, "animateOnFocus")) ||
            AnimSpecHasBackground(GetProp(node, "animateOnBlur"));

        state.IdleSurface = idleSurface;
        state.FocusSurface = focusSurface;
        state.IdleForeground = idleFg;
        state.FocusForeground = focusFg;
        state.IdlePlaceholder = idlePh;
        state.FocusPlaceholder = focusPh;
        state.IdleBorder = idleBorder;
        state.FocusBorder = focusBorder;
        state.IdleBorderThickness = idleThickness;
        state.FocusBorderThickness = focusThickness;
        state.IsSearchBar = isSearchBar;
        var animatedFill = state.AnimationOwnsSurface && !isNewState;
        ApplyTextFieldFluentResources(tb, state, includeSurface: !animatedFill);

        void ApplyFocused(bool focused, bool includeSurface)
        {
            if (!TextFieldChromeStates.TryGetValue(tb, out var st))
                return;
            if (includeSurface)
            {
                var fill = focused && st.FocusSurface is not null ? st.FocusSurface : st.IdleSurface;
                PinTextFieldSurface(tb, fill);
            }
            tb.Foreground = focused && st.FocusForeground is not null
                ? st.FocusForeground
                : st.IdleForeground;
            var ph = focused && st.FocusPlaceholder is not null
                ? st.FocusPlaceholder
                : st.IdlePlaceholder;
            if (ph is not null)
                ApplyPlaceholderColor(tb, ph);
            if (st.IsSearchBar)
                return;
            tb.BorderBrush = focused ? st.FocusBorder : st.IdleBorder;
            tb.BorderThickness = new Avalonia.Thickness(
                focused ? st.FocusBorderThickness : st.IdleBorderThickness);
        }

        ApplyFocused(tb.IsFocused, includeSurface: !animatedFill);

        if (!wireFocusHandlers || state.FocusHandlersWired)
            return;
        state.FocusHandlersWired = true;
        tb.GotFocus += (_, _) => ApplyFocused(true, includeSurface: !state.AnimationOwnsSurface);
        tb.LostFocus += (_, _) => ApplyFocused(false, includeSurface: !state.AnimationOwnsSurface);
    }

    private static bool AnimSpecHasBackground(object? spec)
        => spec is not null && TryGetAnimDictString(spec, "background", out var bg) && !string.IsNullOrWhiteSpace(bg);

    /// <summary>
    /// Fluent TextBox paints <c>:pointerover</c> / <c>:focus</c> on the template
    /// <c>Border#PART_BorderElement</c> from TextControl* resources, which outrank
    /// <see cref="TextBox.Background"/>. Point those resources at the declared idle /
    /// focus chrome so the Property trigger fill is what Fluent draws.
    /// </summary>
    private static void ApplyTextFieldFluentResources(TextBox tb, TextFieldChromeState st, bool includeSurface)
    {
        var res = tb.Resources;
        if (!st.IsSearchBar)
        {
            if (includeSurface)
            {
                res["TextControlBackground"] = st.IdleSurface;
                res["TextControlBackgroundPointerOver"] = st.IdleSurface;
                res["TextControlBackgroundFocused"] = st.FocusSurface ?? st.IdleSurface;
            }
            res["TextControlBorderBrush"] = st.IdleBorder;
            res["TextControlBorderBrushPointerOver"] = st.IdleBorder;
            res["TextControlBorderBrushFocused"] = st.FocusBorder;
            res["TextControlBorderThemeThickness"] = new Avalonia.Thickness(st.IdleBorderThickness);
            res["TextControlBorderThemeThicknessFocused"] = new Avalonia.Thickness(st.FocusBorderThickness);
        }
        res["TextControlForeground"] = st.IdleForeground;
        res["TextControlForegroundPointerOver"] = st.IdleForeground;
        res["TextControlForegroundFocused"] = st.FocusForeground ?? st.IdleForeground;
        if (st.IdlePlaceholder is not null)
        {
            res["TextControlPlaceholderForeground"] = st.IdlePlaceholder;
            res["TextControlPlaceholderForegroundPointerOver"] = st.IdlePlaceholder;
        }
        if ((st.FocusPlaceholder ?? st.IdlePlaceholder) is { } focusPh)
            res["TextControlPlaceholderForegroundFocused"] = focusPh;
    }

    private sealed class TextFieldChromeState
    {
        public IBrush IdleSurface = Brushes.White;
        public IBrush? FocusSurface;
        public IBrush IdleForeground = Brushes.Black;
        public IBrush? FocusForeground;
        public IBrush? IdlePlaceholder;
        public IBrush? FocusPlaceholder;
        public IBrush IdleBorder = Brushes.Transparent;
        public IBrush FocusBorder = Brushes.Black;
        public double IdleBorderThickness;
        public double FocusBorderThickness = 1;
        public bool IsSearchBar;
        public bool FocusHandlersWired;
        public bool AnimationOwnsSurface;
    }

    private static readonly ConditionalWeakTable<TextBox, TextFieldChromeState> TextFieldChromeStates = new();

    /// <summary>
    /// Resolve the editor inside optional MAUI SearchBar chrome (Border → Grid → TextBox).
    /// Plain TextField is the control itself; Entry may be wrapped in a single Decorator.
    /// </summary>
    internal static TextBox? FindMountedTextBox(Control control)
    {
        if (control is TextBox direct)
            return direct;
        if (control is not Decorator shell)
            return null;
        if (shell.Child is TextBox child)
            return child;
        // HOST_PARITY: SearchBarTextFieldInPlacePatch
        if (shell.Child is Grid grid)
        {
            foreach (var c in grid.Children)
            {
                if (c is TextBox tb)
                    return tb;
            }
        }
        return null;
    }

    private void AbsorbTextFieldsIntoModel(object? msg)
    {
        // HOST_PARITY: EntryTextOnTap — MAUI reads Entry.Text when the button is tapped.
        if (_model is null)
            return;
        _ = MessageTypeName(msg);
        foreach (var kv in _textFieldsByFocusKey.ToList())
        {
            var key = kv.Key;
            var tb = kv.Value;
            if (tb.Parent is null || TopLevel.GetTopLevel(tb) is null)
            {
                _textFieldsByFocusKey.Remove(key);
                continue;
            }
            if (string.IsNullOrWhiteSpace(key)
                || key.StartsWith("auto:", StringComparison.OrdinalIgnoreCase))
                continue;
            var text = tb.Text ?? "";
            var updated = _workspace.Interpreter.SendMessage(
                _model, "at:putImmutable:", new StSymbol(key), text);
            if (updated is not null)
                _model = updated;
        }
    }

    private static string? MessageTypeName(object? msg)
    {
        if (msg is StSymbol sym)
            return sym.Name;
        if (msg is Dictionary<object, object?> dict)
        {
            foreach (var kv in dict)
            {
                var k = kv.Key is StSymbol ks ? ks.Name : kv.Key?.ToString();
                if (!string.Equals(k, "type", StringComparison.OrdinalIgnoreCase))
                    continue;
                return kv.Value is StSymbol vs ? vs.Name : kv.Value?.ToString()?.TrimStart('#');
            }
        }
        return msg?.ToString()?.TrimStart('#');
    }

    private void RegisterTextFieldFocusKey(TextBox tb, StWidgetNode node)
    {
        var key = ResolveTextFieldFocusKey(node);
        if (key is null) return;
        tb.Tag = key;
        _textFieldsByFocusKey[key] = tb;
    }

    private string? ResolveTextFieldFocusKey(StWidgetNode node)
    {
        var raw = GetProp(node, "focusKey");
        if (raw is StSymbol sym && !string.IsNullOrWhiteSpace(sym.Name))
            return sym.Name;
        if (raw is not null)
        {
            var s = raw.ToString()?.Trim().TrimStart('#');
            if (!string.IsNullOrWhiteSpace(s))
                return s;
        }

        // Stable across rebuilds while the TextField order in the tree stays the same.
        // Always register when nextFocusKey: is present (SetFocus chain).
        if (GetProp(node, "onChange") is null &&
            GetProp(node, "text") is null &&
            GetProp(node, "nextFocusKey") is null &&
            GetProp(node, "focusKey") is null)
            return null;
        var ph = GetProp(node, "placeholder")?.ToString() ?? "field";
        return $"auto:{ph}:{_textFieldFocusSeq++}";
    }

    /// <summary>MAUI SetFocusOnEntryCompleted — focus the TextField registered under <paramref name="key"/>.</summary>
    private void FocusTextFieldByKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        key = key.Trim().TrimStart('#');
        _forceFocusKey = key;
        _retainTextFocusKey = key;
        _retainTextCaret = 0;
        _retainTextSelStart = 0;
        _retainTextSelEnd = 0;
        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosed) return;
            if (!_textFieldsByFocusKey.TryGetValue(key, out var nextTb))
                return;
            nextTb.Focus();
            var len = nextTb.Text?.Length ?? 0;
            nextTb.CaretIndex = len;
            nextTb.SelectionStart = len;
            nextTb.SelectionEnd = len;
            _forceFocusKey = null;
        }, Avalonia.Threading.DispatcherPriority.Input);
    }

    private void RestoreFocusedTextField()
    {
        var key = _forceFocusKey ?? _retainTextFocusKey;
        if (key is null) return;
        if (!_textFieldsByFocusKey.TryGetValue(key, out var tb)) return;
        var caret = _forceFocusKey is not null ? (tb.Text?.Length ?? 0) : _retainTextCaret;
        var selStart = _forceFocusKey is not null ? caret : _retainTextSelStart;
        var selEnd = _forceFocusKey is not null ? caret : _retainTextSelEnd;
        var clearForce = _forceFocusKey is not null;
        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosed) return;
            tb.Focus();
            var len = tb.Text?.Length ?? 0;
            tb.CaretIndex = Math.Clamp(caret, 0, len);
            tb.SelectionStart = Math.Clamp(selStart, 0, len);
            tb.SelectionEnd = Math.Clamp(selEnd, 0, len);
            if (clearForce)
                _forceFocusKey = null;
        }, Avalonia.Threading.DispatcherPriority.Input);
    }

    private void CaptureScrollOffsets()
    {
        _retainScrollOffsets.Clear();
        var navKey = GetScrollNavigationKey(_model);
        // New route/sample must open at the top — do not reuse the previous page's offset.
        if (!string.Equals(navKey, _scrollNavKey, StringComparison.Ordinal))
        {
            _scrollNavKey = navKey;
            _carouselCarryOffset = null;
            _carouselCarryPosition = -1;
            return;
        }

        CaptureCarouselCarry();
        if (_host.Child is null) return;
        foreach (var sv in _host.GetVisualDescendants().OfType<ScrollViewer>())
        {
            // carouselPosition: owns Offset — retaining it undoes WireCarouselPager SnapTo (dot tap).
            if (sv.Tag is CarouselPagerState) continue;
            _retainScrollOffsets.Add(sv.Offset);
        }
    }

    /// <summary>
    /// Stamp retained offset while building so the first painted frame is already scrolled
    /// (avoids a one-frame jump to top when MVU replaces the ScrollViewer).
    /// </summary>
    private void ApplyRetainedScrollOffset(ScrollViewer sv)
    {
        if (_scrollRestoreIndex >= _retainScrollOffsets.Count) return;
        var offset = _retainScrollOffsets[_scrollRestoreIndex++];
        sv.Offset = offset;
        // First layout often clamps Offset to 0 before extent exists — pin once after measure.
        void OnLayout(object? sender, EventArgs e)
        {
            sv.LayoutUpdated -= OnLayout;
            if (_isClosed) return;
            if (sv.Offset != offset)
                sv.Offset = offset;
        }
        sv.LayoutUpdated += OnLayout;
    }

    private sealed class RefreshViewState
    {
        public bool IsRefreshing { get; set; }
        public StBlock? OnRefresh { get; set; }
        public bool PullArmed { get; set; }
        public double PullPx { get; set; }
        public Avalonia.Point? PullOrigin { get; set; }
    }

    /// <summary>
    /// HOST_PARITY: RefreshViewPointerPull — spinner while <c>isRefreshing:</c>;
    /// pointer pull at top fires <c>onRefresh:</c> (MAUI Command). No wheel/fling refresh.
    /// </summary>
    private Control BuildRefreshView(StWidgetNode node)
    {
        var refreshing = GetProp(node, "isRefreshing") is true;
        var onRefresh = GetProp(node, "onRefresh") as StBlock
                        ?? GetProp(node, "onTap") as StBlock;

        var root = new DockPanel { LastChildFill = true };
        var state = new RefreshViewState { IsRefreshing = refreshing, OnRefresh = onRefresh };
        root.Tag = state;

        var accent = new SolidColorBrush(Color.Parse("#512BD4"));
        var glyph = new TextBlock
        {
            Text = "⟳",
            FontSize = 28,
            FontWeight = FontWeight.SemiBold,
            Foreground = accent,
            Width = 36,
            Height = 36,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        if (refreshing)
            StartIndeterminateSpin(glyph);

        var chrome = new Border
        {
            Height = refreshing ? 48 : 0,
            IsVisible = refreshing,
            Background = Brushes.Transparent,
            Child = new Panel { Children = { glyph } }
        };
        DockPanel.SetDock(chrome, Dock.Top);
        root.Children.Add(chrome);

        Control body = node.Children.Count > 0
            ? BuildControl(node.Children[0])
            : new Panel();
        root.Children.Add(body);

        if (FindDescendantScrollViewer(body) is { } sv)
            WireRefreshPull(sv, state);

        return root;
    }

    private static ScrollViewer? FindDescendantScrollViewer(Control root)
    {
        if (root is ScrollViewer sv)
            return sv;
        if (root is Panel panel)
        {
            foreach (var child in panel.Children)
            {
                if (child is Control c && FindDescendantScrollViewer(c) is { } found)
                    return found;
            }
        }
        else if (root is Decorator dec && dec.Child is Control inner)
            return FindDescendantScrollViewer(inner);
        else if (root is ContentControl cc && cc.Content is Control content)
            return FindDescendantScrollViewer(content);
        return null;
    }

    private void WireRefreshPull(ScrollViewer sv, RefreshViewState state)
    {
        // HOST_PARITY: RefreshViewPointerPull — pointer drag only (no wheel/trackpad fling).
        const double threshold = 72;

        void ResetPull()
        {
            state.PullArmed = false;
            state.PullPx = 0;
            state.PullOrigin = null;
        }

        void Fire()
        {
            if (_isClosed || state.IsRefreshing || state.OnRefresh is null)
                return;
            state.IsRefreshing = true;
            ResetPull();
            var block = state.OnRefresh;
            EnqueueMvuWork(() => block?.Value());
        }

        sv.ScrollChanged += (_, _) =>
        {
            // Any real scroll away from the top cancels an in-progress pull.
            if (sv.Offset.Y > 1)
                ResetPull();
        };

        sv.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (state.IsRefreshing || sv.Offset.Y > 1) return;
            state.PullArmed = true;
            state.PullPx = 0;
            state.PullOrigin = e.GetPosition(sv);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        sv.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
        {
            if (!state.PullArmed || state.IsRefreshing || state.PullOrigin is null) return;
            if (sv.Offset.Y > 1)
            {
                ResetPull();
                return;
            }

            var y = e.GetPosition(sv).Y - state.PullOrigin.Value.Y;
            // Drag toward top-of-list content (negative Y) is a normal scroll, not pull.
            if (y <= 0)
            {
                state.PullPx = 0;
                return;
            }

            state.PullPx = y;
            if (state.PullPx >= threshold)
                Fire();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        sv.AddHandler(InputElement.PointerReleasedEvent, (_, _) =>
        {
            ResetPull();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        sv.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) =>
        {
            ResetPull();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private sealed class SwipeViewState
    {
        public TranslateTransform ContentX { get; set; } = new();
        public double ActionWidth { get; set; } = 88;
        public bool Dragging { get; set; }
        public Avalonia.Point? Origin { get; set; }
        public double StartX { get; set; }
        public Action? SyncChrome { get; set; }
    }

    /// <summary>
    /// HOST_PARITY: RaisedButtonPress — a gradient face lifted on a drop shadow.
    /// While held, the face sinks by 0.75 * depth: and the shadow fades almost away.
    /// A quick click still plays the whole press; release springs the face back, then
    /// onTap: dispatches (dispatching first would rebuild the tree mid-spring).
    /// </summary>
    private Control BuildRaisedButton(StWidgetNode node)
    {
        var faceColor = ParseBrush(GetProp(node, "backgroundColor")) is SolidColorBrush solid
            ? solid.Color
            : Color.Parse("#E0E0E0");
        var ink = ParseBrush(GetProp(node, "foregroundColor") ?? GetProp(node, "color"))
            ?? new SolidColorBrush(Color.Parse("#1C1C1E"));
        var edge = ParseBrush(GetProp(node, "borderColor"))
            ?? new SolidColorBrush(ShadeRaisedColor(faceColor, -0.35));
        var depth = Math.Max(0, GetDoubleProp(node, "depth", 4));
        var pressMs = Math.Max(0, (int)GetDoubleProp(node, "pressAnimationMs", 80));
        var padding = TryParseThickness(GetProp(node, "padding"), out var padTh)
            ? padTh
            : new Avalonia.Thickness(GetDoubleProp(node, "padding", 10));
        var (dirX, dirY, shadowOn) = RaisedShadowDirection(GetProp(node, "shadowEdges"));

        var face = new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new Avalonia.RelativePoint(0.5, 0, Avalonia.RelativeUnit.Relative),
                EndPoint = new Avalonia.RelativePoint(0.5, 1, Avalonia.RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(ShadeRaisedColor(faceColor, 0.25), 0),
                    new GradientStop(faceColor, 0.5),
                    new GradientStop(ShadeRaisedColor(faceColor, -0.15), 1)
                }
            },
            BorderBrush = edge,
            BorderThickness = new Avalonia.Thickness(1),
            CornerRadius = ParseCornerRadiusProp(GetProp(node, "cornerRadius"), 12),
            Padding = padding,
            // Swift (VStack .leading) and Compose (wrapContentWidth) start-align; Stretch would centre a sized face.
            HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Left),
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            Child = new TextBlock
            {
                Text = PropAsString(GetProp(node, "text")) ?? "",
                Foreground = ink,
                FontSize = GetDoubleProp(node, "fontSize", 16),
                FontWeight = HasFlag(node, "bold") ? FontWeight.Bold : FontWeight.Normal,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        if (HasFlag(node, "nativePress"))
            return BuildNativeRaisedButton(node, face, depth, pressMs, dirX, dirY, shadowOn);

        var translate = EnsureTranslateTransform(face);
        var pressed = 0.0;
        var generation = 0;
        void Apply(double p)
        {
            pressed = p;
            translate.X = dirX * depth * 0.75 * p;
            translate.Y = dirY * depth * 0.75 * p;
            face.BoxShadow = new BoxShadows(new BoxShadow
            {
                OffsetX = dirX * depth * (1 - 0.85 * p),
                OffsetY = dirY * depth * (1 - 0.85 * p),
                Blur = Math.Max(0, depth * (1.5 - 1.25 * p)),
                Spread = 0,
                Color = Color.FromArgb(shadowOn ? (byte)Math.Round(255 * (0.35 - 0.27 * p)) : (byte)0, 0, 0, 0)
            });
        }
        Task AnimateTo(double target)
        {
            var gen = ++generation;
            var from = pressed;
            return AnimateDoubleAsync(pressMs, t =>
            {
                if (gen != generation || _isClosed) return;
                var eased = 1 - (1 - t) * (1 - t);
                Apply(from + (target - from) * eased);
            });
        }
        Apply(0);

        var onTap = GetProp(node, "onTap");
        var held = false;
        var pressTask = Task.CompletedTask;
        face.PointerPressed += (_, e) =>
        {
            if (!face.IsEnabled || IsWidgetDisabled(node))
                return;
            if (e.Pointer.Type == PointerType.Mouse && !e.GetCurrentPoint(face).Properties.IsLeftButtonPressed)
                return;
            e.Handled = true;
            e.Pointer.Capture(face);
            held = true;
            pressTask = AnimateTo(1);
        };
        face.PointerReleased += async (_, e) =>
        {
            if (!held)
                return;
            held = false;
            e.Handled = true;
            var p = e.GetPosition(face);
            var inside = p.X >= 0 && p.Y >= 0 && p.X <= face.Bounds.Width && p.Y <= face.Bounds.Height;
            e.Pointer.Capture(null);
            await pressTask;
            await AnimateTo(0);
            if (!inside || _isClosed)
                return;
            if (LiveEditBlocksWidgetTap)
                return;
            void DispatchTap()
            {
                if (onTap is StBlock tapBlock)
                    EnqueueMvuWork(() => tapBlock.Value());
                else if (onTap is Action action)
                    EnqueueMvuWork(action);
            }
            // animateOnTap: plays after the spring-back, then dispatches (the rebuild would cut it short).
            var tapAnim = ResolveTapAnimation(GetProp(node, "animateOnTap"));
            if (tapAnim is not null)
                await PlayWidgetAnimationThen(face, tapAnim, DispatchTap);
            else
                DispatchTap();
        };
        face.PointerCaptureLost += (_, _) =>
        {
            if (!held)
                return;
            held = false;
            _ = AnimateTo(0);
        };
        return face;
    }

    /// <summary>
    /// HOST_PARITY: RaisedButtonNativePress — nativePress: true wraps the same face in a real
    /// Avalonia Button: its :pressed pseudo-class drives the sink and shadow through style setters,
    /// and BoxShadowsTransition / TransformOperationsTransition animate them. Click fires on
    /// release, so dispatch waits for the spring-back (the MVU rebuild would cut it short).
    /// </summary>
    private Control BuildNativeRaisedButton(
        StWidgetNode node, Border face, double depth, int pressMs, double dirX, double dirY, bool shadowOn)
    {
        BoxShadows ShadowAt(double p) => new(new BoxShadow
        {
            OffsetX = dirX * depth * (1 - 0.85 * p),
            OffsetY = dirY * depth * (1 - 0.85 * p),
            Blur = Math.Max(0, depth * (1.5 - 1.25 * p)),
            Spread = 0,
            Color = Color.FromArgb(shadowOn ? (byte)Math.Round(255 * (0.35 - 0.27 * p)) : (byte)0, 0, 0, 0)
        });

        var duration = TimeSpan.FromMilliseconds(pressMs);
        face.Classes.Add("raisedFace");
        face.HorizontalAlignment = HorizontalAlignment.Stretch;
        face.ClearValue(Border.BoxShadowProperty);
        face.ClearValue(Visual.RenderTransformProperty);
        face.Transitions = new Transitions
        {
            new BoxShadowsTransition { Property = Border.BoxShadowProperty, Duration = duration, Easing = new CubicEaseOut() },
            new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = duration, Easing = new CubicEaseOut() }
        };

        var btn = new Button
        {
            Content = face,
            Padding = new Avalonia.Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Avalonia.Thickness(0),
            HorizontalAlignment = ResolveHorizontalAlignment(node, HorizontalAlignment.Left),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            IsEnabled = !IsWidgetDisabled(node),
            ClipToBounds = false
        };
        // Local value outranks Fluent's Button:pressed scale(0.98); animateOnTap: spins this group.
        EnsureTransformGroup(btn);
        // The template presenter clips to the face bounds and would cut off the drop shadow.
        btn.Styles.Add(new Style(x => x.OfType<Button>().Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"))
        {
            Setters = { new Setter(Visual.ClipToBoundsProperty, false) }
        });

        var sink = FormattableString.Invariant($"translate({dirX * depth * 0.75:0.##}px,{dirY * depth * 0.75:0.##}px)");
        // Resting values must come from a style too: a local value would outrank the :pressed setters.
        btn.Styles.Add(new Style(x => x.OfType<Button>().Descendant().OfType<Border>().Class("raisedFace"))
        {
            Setters =
            {
                new Setter(Border.BoxShadowProperty, ShadowAt(0)),
                new Setter(Visual.RenderTransformProperty, Avalonia.Media.Transformation.TransformOperations.Parse("translate(0px,0px)"))
            }
        });
        btn.Styles.Add(new Style(x => x.OfType<Button>().Class(":pressed").Descendant().OfType<Border>().Class("raisedFace"))
        {
            Setters =
            {
                new Setter(Border.BoxShadowProperty, ShadowAt(1)),
                new Setter(Visual.RenderTransformProperty, Avalonia.Media.Transformation.TransformOperations.Parse(sink))
            }
        });
        // Fluent repaints its template presenter on hover/press; the face is the only chrome.
        foreach (var state in new[] { ":pointerover", ":pressed" })
        {
            btn.Styles.Add(new Style(x => x.OfType<Button>().Class(state).Template().OfType<Avalonia.Controls.Presenters.ContentPresenter>().Name("PART_ContentPresenter"))
            {
                Setters =
                {
                    new Setter(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty, Brushes.Transparent),
                    new Setter(Avalonia.Controls.Presenters.ContentPresenter.BorderBrushProperty, Brushes.Transparent)
                }
            });
        }

        var onTap = GetProp(node, "onTap");
        btn.Click += async (_, _) =>
        {
            await Task.Delay(pressMs);
            if (_isClosed)
                return;
            if (LiveEditBlocksWidgetTap)
                return;
            void DispatchTap()
            {
                if (onTap is StBlock tapBlock)
                    EnqueueMvuWork(() => tapBlock.Value());
                else if (onTap is Action action)
                    EnqueueMvuWork(action);
            }
            var tapAnim = ResolveTapAnimation(GetProp(node, "animateOnTap"));
            if (tapAnim is not null)
                await PlayWidgetAnimationThen(btn, tapAnim, DispatchTap);
            else
                DispatchTap();
        };
        return btn;
    }

    /// <summary>
    /// shadowEdges: names the edges that cast shadow (default bottom + right): any of
    /// top/bottom/left/right, all, or none, as a string, symbol, or #( ) array.
    /// Opposite edges cancel, so #all is an even halo with no press travel.
    /// </summary>
    private static (double X, double Y, bool Visible) RaisedShadowDirection(object? raw)
    {
        var text = raw switch
        {
            null => "",
            string s => s,
            System.Collections.IEnumerable items => string.Join(" ", items.Cast<object?>().Select(i => PropAsString(i) ?? i?.ToString())),
            _ => PropAsString(raw) ?? raw.ToString() ?? ""
        };
        text = text.ToLowerInvariant();
        if (text.Contains("none"))
            return (0, 0, false);
        var all = text.Contains("all");
        var left = all || text.Contains("left");
        var right = all || text.Contains("right");
        var top = all || text.Contains("top");
        var bottom = all || text.Contains("bottom");
        if (!left && !right && !top && !bottom)
            return (1, 1, true);
        return ((right ? 1 : 0) - (left ? 1 : 0), (bottom ? 1 : 0) - (top ? 1 : 0), true);
    }

    private static Color ShadeRaisedColor(Color c, double amount)
    {
        byte Mix(byte channel) => amount >= 0
            ? (byte)Math.Clamp((int)Math.Round(channel + (255 - channel) * amount), 0, 255)
            : (byte)Math.Clamp((int)Math.Round(channel * (1 + amount)), 0, 255);
        return Color.FromArgb(c.A, Mix(c.R), Mix(c.G), Mix(c.B));
    }

    // Only one SwipeView open at a time (MAUI closes siblings).
    private static WeakReference<SwipeViewState>? _openSwipe;

    /// <summary>
    /// HOST_PARITY: SwipeViewReveal — swipe content left to reveal <c>rightItems:</c>.
    /// Actions stay hidden until the gesture opens the row (not always-visible Delete).
    /// Closed rows must not show red action corners through Card cornerRadius.
    /// </summary>
    private Control BuildSwipeView(StWidgetNode node)
    {
        var actionsNode = GetProp(node, "rightItems") as StWidgetNode;
        Control actions = actionsNode is not null
            ? BuildControl(actionsNode)
            : new Border
            {
                Width = 88,
                Background = new SolidColorBrush(Color.Parse("#BE123C")),
                Child = new TextBlock
                {
                    Text = "Delete",
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        if (double.IsNaN(actions.Width))
            actions.Width = 88;
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        actions.VerticalAlignment = VerticalAlignment.Stretch;
        // Hidden while closed — otherwise DeepRose shows in the Card's rounded corners.
        actions.IsVisible = false;
        actions.IsHitTestVisible = false;

        Control content = node.Children.Count > 0
            ? BuildControl(node.Children[0])
            : new Panel();

        var state = new SwipeViewState();
        content.RenderTransform = state.ContentX;
        content.RenderTransformOrigin = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative);

        var root = new Border
        {
            ClipToBounds = true,
            Background = Brushes.Transparent,
            Child = new Panel { ClipToBounds = true }
        };
        var panel = (Panel)root.Child!;
        panel.Children.Add(actions);
        panel.Children.Add(content);
        root.Tag = state;

        void SyncActionsChrome()
        {
            var open = state.ContentX.X < -0.5;
            actions.IsVisible = open;
            actions.IsHitTestVisible = open;
        }

        state.SyncChrome = SyncActionsChrome;

        void Close()
        {
            state.ContentX.X = 0;
            SyncActionsChrome();
            if (_openSwipe is not null &&
                _openSwipe.TryGetTarget(out var open) &&
                ReferenceEquals(open, state))
                _openSwipe = null;
        }

        void Open()
        {
            if (_openSwipe is not null &&
                _openSwipe.TryGetTarget(out var prev) &&
                !ReferenceEquals(prev, state))
            {
                prev.ContentX.X = 0;
                prev.SyncChrome?.Invoke();
            }

            state.ContentX.X = -state.ActionWidth;
            SyncActionsChrome();
            _openSwipe = new WeakReference<SwipeViewState>(state);
        }

        void MeasureActions()
        {
            var w = actions.Bounds.Width;
            if (w > 1)
                state.ActionWidth = w;
            else if (!double.IsNaN(actions.Width) && actions.Width > 1)
                state.ActionWidth = actions.Width;
        }

        root.LayoutUpdated += (_, _) => MeasureActions();

        content.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            MeasureActions();
            state.Dragging = true;
            state.Origin = e.GetPosition(root);
            state.StartX = state.ContentX.X;
            e.Pointer.Capture(content);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        content.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
        {
            if (!state.Dragging || state.Origin is null) return;
            var dx = e.GetPosition(root).X - state.Origin.Value.X;
            var next = Math.Clamp(state.StartX + dx, -state.ActionWidth, 0);
            state.ContentX.X = next;
            SyncActionsChrome();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        void EndDrag()
        {
            if (!state.Dragging) return;
            state.Dragging = false;
            state.Origin = null;
            if (state.ContentX.X <= -state.ActionWidth * 0.45)
                Open();
            else
                Close();
        }

        content.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            e.Pointer.Capture(null);
            EndDrag();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        content.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) => EndDrag(),
            RoutingStrategies.Tunnel, handledEventsToo: true);

        return root;
    }

    /// <summary>Tagged on carousel ScrollViewers so scroll retain/restore does not fight Position.</summary>
    private sealed class CarouselPagerState
    {
        public required Panel Content { get; set; }
        public int ModelPosition { get; set; }
        public int DotCount { get; set; }
        public StBlock? OnPosition { get; set; }
        public int LastSent { get; set; }
        public bool Applying { get; set; }
        public bool PointerDown { get; set; }
        public CancellationTokenSource? DebounceCts { get; set; }
        public CancellationTokenSource? SettleCts { get; set; }
        public CancellationTokenSource? SnapCts { get; set; }
        /// <summary>Page the in-flight Offset scrub is heading toward.</summary>
        public int? AnimatingTo { get; set; }
        /// <summary>Offset from the previous pager so a rebuild can animate instead of jumping.</summary>
        public Vector? HoldCarry { get; set; }
        /// <summary>Snap or animate to a Position; animate=true for IndicatorView dot taps.</summary>
        public Action<int, bool>? SnapTo { get; set; }
    }

    /// <summary>
    /// MAUI CarouselView ↔ IndicatorView: <c>carouselPosition:</c> is the highlighted dot
    /// (or page when <c>carouselDotCount:</c> is 0). Each page is one viewport wide.
    /// When dots match pages, the nearest page is the highlighted dot (0,1,2,3).
    /// Fewer dots than pages still map first=start and last=end.
    /// Dot taps swipe-scrub Offset on animation frames (distance-scaled duration).
    /// </summary>
    private void WireCarouselPager(
        ScrollViewer sv,
        Panel content,
        int modelPosition,
        int dotCount,
        StBlock? onPosition)
    {
        var state = new CarouselPagerState
        {
            Content = content,
            ModelPosition = modelPosition,
            DotCount = dotCount,
            OnPosition = onPosition,
            LastSent = modelPosition
        };
        sv.Tag = state;
        // carousel rebuild keeps the previous Offset so a dot tap can animate
        if (_carouselCarryOffset is Vector carry
            && _carouselCarryPosition >= 0
            && _carouselCarryPosition != modelPosition)
        {
            state.HoldCarry = carry;
            sv.Offset = carry;
        }

        void SnapTo(int position, bool animate)
        {
            var pages = ResolveCarouselPages(state.Content);
            FitCarouselPagesToViewport(sv, pages);
            sv.UpdateLayout();
            if (animate && state.HoldCarry is Vector hold)
            {
                sv.Offset = hold;
                state.HoldCarry = null;
            }
            if (pages.Children.Count == 0) return;
            var pageIdx = CarouselPageForPosition(position, state.DotCount, pages.Children.Count);
            var child = pages.Children[pageIdx];
            if (child.Bounds.Width <= 0 && child.Bounds.Height <= 0)
            {
                void Retry(object? _, EventArgs __)
                {
                    sv.LayoutUpdated -= Retry;
                    if (!_isClosed) SnapTo(position, animate);
                }
                sv.LayoutUpdated += Retry;
                return;
            }
            var x = CarouselPageOffsetX(sv, state.Content, pages, pageIdx);
            if (double.IsNaN(x) || double.IsInfinity(x)) return;
            var target = new Vector(Math.Max(0, x), sv.Offset.Y);
            if (Math.Abs(sv.Offset.X - target.X) < 0.5 && Math.Abs(sv.Offset.Y - target.Y) < 0.5)
            {
                state.LastSent = position;
                state.ModelPosition = position;
                return;
            }

            state.SnapCts?.Cancel();
            state.SnapCts?.Dispose();
            state.SnapCts = null;

            if (!animate)
            {
                state.LastSent = position;
                state.ModelPosition = position;
                state.Applying = true;
                try { sv.Offset = target; }
                finally { state.Applying = false; }
                return;
            }

            // Cmd swipe:to: / finger-like scrub — do not preset ModelPosition or hold
            // Applying; ScheduleReport must update #indicatorIndex the same way as a swipe.
            var cts = new CancellationTokenSource();
            state.SnapCts = cts;
            state.AnimatingTo = position;
            _ = AnimateCarouselOffsetAsync(sv, state, cts, target);
        }

        state.SnapTo = SnapTo;

        void ScheduleReport()
        {
            if (_isClosed || state.Applying || state.OnPosition is null) return;
            state.DebounceCts?.Cancel();
            state.DebounceCts?.Dispose();
            state.DebounceCts = new CancellationTokenSource();
            var token = state.DebounceCts.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(50, token).ConfigureAwait(false);
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        if (_isClosed || token.IsCancellationRequested || state.Applying) return;
                        if (state.OnPosition is null) return;
                        var pages = ResolveCarouselPages(state.Content);
                        FitCarouselPagesToViewport(sv, pages);
                        var dots = state.DotCount > 0
                            ? state.DotCount
                            : pages.Children.Count;
                        var idx = CarouselDotIndex(sv, pages, Math.Max(dots, 1));
                        if (idx == state.LastSent) return;
                        // Keep ModelPosition in sync so TryPatch does not SnapTo mid-scroll.
                        state.LastSent = idx;
                        state.ModelPosition = idx;
                        var block = state.OnPosition;
                        EnqueueMvuWork(() =>
                        {
                            if (block is not null)
                                block.Value(idx);
                            else
                                DispatchMessage(new Dictionary<object, object?>
                                {
                                    [new StSymbol("type")] = new StSymbol("selectIndicator"),
                                    [new StSymbol("value")] = idx
                                });
                        });
                    });
                }
                catch (OperationCanceledException)
                {
                    // superseded by a newer scroll tick
                }
            }, token);
        }

        void OnLayoutUpdated(object? sender, EventArgs e)
        {
            if (_isClosed) return;
            var pages = ResolveCarouselPages(state.Content);
            if (pages.Children.Count == 0) return;
            FitCarouselPagesToViewport(sv, pages);
            var pageWidth = CarouselPageWidth(sv, pages);
            if (pageWidth <= 8 || pages.Children[0].Bounds.Width < pageWidth * 0.9) return;
            sv.LayoutUpdated -= OnLayoutUpdated;
            SnapCarouselAfterLayout(sv, state, SnapTo);
        }

        sv.LayoutUpdated += OnLayoutUpdated;
        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosed) return;
            FitCarouselPagesToViewport(sv, ResolveCarouselPages(state.Content));
            SnapCarouselAfterLayout(sv, state, SnapTo);
        }, DispatcherPriority.Loaded);

        void ScheduleSnapToPage()
        {
            // finger swipe snaps the page left edge to the carousel window
            if (_isClosed || state.Applying || state.PointerDown || state.SnapCts is not null)
                return;
            state.SettleCts?.Cancel();
            state.SettleCts?.Dispose();
            state.SettleCts = new CancellationTokenSource();
            var token = state.SettleCts.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(90, token).ConfigureAwait(false);
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        if (_isClosed || token.IsCancellationRequested) return;
                        if (state.Applying || state.PointerDown || state.SnapCts is not null) return;
                        if (state.SnapTo is null) return;
                        var pages = ResolveCarouselPages(state.Content);
                        FitCarouselPagesToViewport(sv, pages);
                        if (pages.Children.Count == 0) return;
                        var page = NearestCarouselPage(sv, pages);
                        if (page < 0) return;
                        var dots = state.DotCount > 0 ? state.DotCount : pages.Children.Count;
                        var pos = dots >= pages.Children.Count || pages.Children.Count <= 1
                            ? page
                            : (int)Math.Round(page * (dots - 1.0) / (pages.Children.Count - 1.0));
                        state.SnapTo(pos, true);
                    });
                }
                catch (OperationCanceledException)
                {
                    // superseded by a newer scroll tick or a finger drag
                }
            }, token);
        }

        sv.AddHandler(InputElement.PointerPressedEvent, (_, _) =>
        {
            state.PointerDown = true;
            state.SettleCts?.Cancel();
            state.SnapCts?.Cancel();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        sv.AddHandler(InputElement.PointerReleasedEvent, (_, _) =>
        {
            state.PointerDown = false;
            ScheduleSnapToPage();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        sv.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) =>
        {
            state.PointerDown = false;
            ScheduleSnapToPage();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        sv.ScrollChanged += (_, _) =>
        {
            ScheduleReport();
            ScheduleSnapToPage();
        };
        sv.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.OffsetProperty)
            {
                _carouselCarryOffset = sv.Offset;
                _carouselCarryPosition = state.ModelPosition;
                ScheduleReport();
                ScheduleSnapToPage();
            }
        };
    }

    /// <summary>Map IndicatorView position onto a carousel page (proportional when dots &lt; pages).</summary>
    private static int CarouselPageForPosition(int position, int dotCount, int pageCount)
    {
        if (pageCount <= 0) return 0;
        if (pageCount == 1) return 0;
        if (dotCount <= 0 || dotCount >= pageCount)
            return Math.Clamp(position, 0, pageCount - 1);
        if (dotCount == 1) return 0;
        position = Math.Clamp(position, 0, dotCount - 1);
        return (int)Math.Round(position * (pageCount - 1.0) / (dotCount - 1.0));
    }

    /// <summary>
    /// MAUI CarouselView pages are one viewport wide. Size each direct page so Position
    /// is the visible card, not a short content-width strip that only lights the end dots.
    /// </summary>
    private static void FitCarouselPagesToViewport(ScrollViewer sv, Panel pages)
    {
        var width = CarouselPageWidth(sv, pages);
        if (width <= 8) return;
        foreach (var child in pages.Children)
        {
            if (child is not Control control) continue;
            if (double.IsNaN(control.Width) || Math.Abs(control.Width - width) > 0.5)
                control.Width = width;
        }
    }

    private static double CarouselPageWidth(ScrollViewer sv, Panel pages)
    {
        _ = pages;
        return sv.Viewport.Width;
    }

    /// <summary>Offset that puts <paramref name="pageIdx"/> at the carousel window's left edge.</summary>
    private static double CarouselPageOffsetX(ScrollViewer sv, Panel content, Panel pages, int pageIdx)
    {
        if (pageIdx < 0 || pageIdx >= pages.Children.Count)
            return 0;
        var child = pages.Children[pageIdx];
        var inViewer = child.TranslatePoint(new Avalonia.Point(0, 0), sv);
        if (inViewer is { } viewerPoint && !double.IsNaN(viewerPoint.X))
            return Math.Max(0, sv.Offset.X + viewerPoint.X);
        var relative = child.TranslatePoint(new Avalonia.Point(0, 0), content);
        if (relative is { } point && !double.IsNaN(point.X) && (pageIdx == 0 || point.X > 0.5))
            return point.X;
        var spacing = content is StackPanel stack ? stack.Spacing : 0;
        var width = child.Bounds.Width > 0.5
            ? child.Bounds.Width
            : pages.Children[0].Bounds.Width;
        return pageIdx * (width + spacing);
    }

    /// <summary>
    /// Highlight the visible page when each page is a viewport (4 cards → dots 0,1,2,3).
    /// Fewer dots than pages still map first=start and last=end.
    /// </summary>
    private static int CarouselDotIndex(ScrollViewer sv, Panel pages, int dotCount)
    {
        if (dotCount <= 1) return 0;
        var pageCount = pages.Children.Count;
        if (pageCount > 1)
        {
            var page = NearestCarouselPage(sv, pages);
            if (page >= 0)
            {
                if (dotCount >= pageCount)
                    return Math.Clamp(page, 0, dotCount - 1);
                return (int)Math.Round(page * (dotCount - 1.0) / (pageCount - 1.0));
            }
        }
        return ProportionalCarouselDotIndex(sv, dotCount);
    }

    private static int NearestCarouselPage(ScrollViewer sv, Panel pages)
    {
        var best = -1;
        var bestDist = double.MaxValue;
        for (var i = 0; i < pages.Children.Count; i++)
        {
            var inViewer = pages.Children[i].TranslatePoint(new Avalonia.Point(0, 0), sv);
            if (inViewer is null) continue;
            var dist = Math.Abs(inViewer.Value.X);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = i;
            }
        }
        return best;
    }

    /// <summary>Scroll progress 0..1 → highlighted dot 0..dotCount-1 (first=start, last=end).</summary>
    private static int ProportionalCarouselDotIndex(ScrollViewer sv, int dotCount)
    {
        if (dotCount <= 1) return 0;
        var max = sv.Extent.Width - sv.Viewport.Width;
        if (max <= 1)
            return 0;
        var progress = Math.Clamp(sv.Offset.X / max, 0, 1);
        return (int)Math.Round(progress * (dotCount - 1));
    }

    /// <summary>
    /// Update Card/Border fill when only <c>backgroundColor:</c> (and equal onTap) changed.
    /// </summary>
    private bool TryPatchCardBackgroundInPlace(Border border, StWidgetNode prev, StWidgetNode next)
    {
        if (prev.Children.Count != next.Children.Count)
            return false;
        var prevBg = GetProp(prev, "backgroundColor");
        var nextBg = GetProp(next, "backgroundColor");
        if (DiffValuesEqual(prevBg, nextBg, ignoreBlockEnv: true))
            return false;
        // Other props (size, radius, onTap body) must stay the same.
        foreach (var kv in prev.Props)
        {
            if (string.Equals(kv.Key, "backgroundColor", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!next.Props.TryGetValue(kv.Key, out var other) ||
                !DiffValuesEqual(kv.Value, other, ignoreBlockEnv: true))
                return false;
        }
        if (prev.Props.Count != next.Props.Count)
            return false;
        var brush = ParseBrush(nextBg);
        if (brush is null)
            return false;
        border.Background = brush;
        // Tap chrome restores the idle fill captured at build. Keep that idle in
        // sync so a selected indicator dot stays solid after the pointer leaves.
        var hover = LiveEditMark.GetTapHoverBrush(border) ?? brush;
        if (ReferenceEquals(hover, LiveEditMark.GetTapIdleBrush(border)))
            hover = brush;
        LiveEditMark.SetTapBrushes(border, brush, hover);
        if (prev.Children.Count > 0 && border.Child is Panel panel &&
            panel.Children.Count == prev.Children.Count)
            ReconcilePanelChildren(panel, prev.Children, next.Children);
        else if (prev.Children.Count == 1 && border.Child is Control only)
        {
            if (!TryApplyWidgetDiff(only, prev.Children[0], next.Children[0]))
            {
                var fresh = BuildControl(next.Children[0]);
                PreserveCellSlot(only, fresh);
                border.Child = fresh;
            }
        }
        return true;
    }

    /// <summary>
    /// When only <c>carouselPosition:</c> / handler change, snap in place instead of rebuilding
    /// (rebuild + scroll restore was fighting Position).
    /// </summary>
    private bool TryPatchCarouselPagerInPlace(ScrollViewer sv, StWidgetNode prev, StWidgetNode next)
    {
        if (sv.Tag is not CarouselPagerState state) return false;
        if (sv.Content is not Panel content) return false;
        state.Content = content;
        if (TryGetDoubleProp(next, "carouselDotCount", out var dotsRaw))
            state.DotCount = Math.Max(0, (int)Math.Round(dotsRaw));

        var pos = TryGetDoubleProp(next, "carouselPosition", out var carouselPos)
            ? (int)Math.Round(carouselPos)
            : state.ModelPosition;
        state.OnPosition = GetProp(next, "onCarouselPosition") as StBlock;
        // Scroll reports already synced ModelPosition. A tap that writes
        // carouselPosition: still needs an animated SnapTo; a hard jump skips
        // the swipe. Cmd swipe:to: uses the same animated path.
        if (pos != state.ModelPosition && state.SnapCts is null)
        {
            if (state.SnapTo is not null)
                state.SnapTo(pos, true);
            else
            {
                state.ModelPosition = pos;
                state.LastSent = pos;
            }
        }

        if (prev.Children.Count != next.Children.Count ||
            content.Children.Count != prev.Children.Count)
            return false;
        ReconcilePanelChildren(content, prev.Children, next.Children);
        FitCarouselPagesToViewport(sv, ResolveCarouselPages(content));
        return true;
    }

    /// <summary>
    /// ScrollView hosts often wrap <c>animalCards</c> (a HorizontalStack) as a single child.
    /// Walk into nested single-child panels so paging indexes the cards.
    /// </summary>
    private static Panel ResolveCarouselPages(Panel content)
    {
        var panel = content;
        while (panel.Children.Count == 1 &&
               panel.Children[0] is Panel nested &&
               nested.Children.Count > 0)
        {
            panel = nested;
        }
        return panel;
    }

    private void RestoreScrollOffsets(int generation)
    {
        if (_retainScrollOffsets.Count == 0) return;
        var offsets = _retainScrollOffsets.ToArray();
        ApplyScrollOffsetsNow(offsets);
        // Before paint (not Loaded): Loaded is late enough to see a visible shake.
        Dispatcher.UIThread.Post(() =>
        {
            if (_isClosed || generation != _scrollRestoreGeneration) return;
            ApplyScrollOffsetsNow(offsets);
        }, DispatcherPriority.Render);
    }

    private void ApplyScrollOffsetsNow(IReadOnlyList<Vector> offsets)
    {
        if (_host.Child is null) return;
        var i = 0;
        foreach (var sv in _host.GetVisualDescendants().OfType<ScrollViewer>())
        {
            if (sv.Tag is CarouselPagerState) continue;
            if (i >= offsets.Count) break;
            var offset = offsets[i++];
            if (sv.Offset != offset)
                sv.Offset = offset;
        }
    }

    /// <summary>Shell navigation identity used to decide whether scroll may be retained.</summary>
    private static string GetScrollNavigationKey(object? model)
    {
        if (model is not Dictionary<object, object?> dict)
            return model?.GetType().Name ?? "";

        static string Lookup(Dictionary<object, object?> d, string name)
        {
            foreach (var kv in d)
            {
                var k = kv.Key is StSymbol s ? s.Name : kv.Key?.ToString()?.TrimStart('#');
                if (string.Equals(k, name, StringComparison.OrdinalIgnoreCase))
                    return kv.Value?.ToString() ?? "";
            }
            return "";
        }

        return Lookup(dict, "route") + "|" + Lookup(dict, "sample");
    }

    /// <summary>
    /// Hover fill feedback without Opacity fades (those wash out transparent/link buttons).
    /// List rows pass a lighter hover color than their selected idle color.
    /// </summary>
    private void WireMvuSelectableChrome(
        Border target,
        IBrush idleBackground,
        IBrush hoverBackground,
        object? onTap,
        object? animateOnTap = null,
        object? onLongPress = null,
        double hoveredScale = 1.0,
        IBrush? pressedBackground = null,
        double pressedRotation = 0,
        int pressAnimationMs = 250,
        double? pressedOpacity = null)
    {
        target.Classes.Add(TapTargetClass);
        LiveEditMark.SetTapBrushes(target, idleBackground, hoverBackground);
        var hasHoverScale = Math.Abs(hoveredScale - 1.0) > 0.001;
        var hasPressedRotation = Math.Abs(pressedRotation) > 0.001;
        var hasPressedFill = pressedBackground is not null;
        var hasPressedOpacity = pressedOpacity is double po && po > 0 && Math.Abs(po - 1.0) > 0.001;
        // Prefer declared hover fill; only darken when hover == idle (no HoveredBackgroundColor).
        var fallbackPressedFill = ReferenceEquals(hoverBackground, idleBackground)
            ? DarkenBrush(hoverBackground, 0.08)
            : hoverBackground;
        var activePressedFill = pressedBackground ?? fallbackPressedFill;
        CancellationTokenSource? longPressCts = null;
        var longPressFired = false;
        const int longPressMs = 500;
        var tapAnimSpec = ResolveTapAnimation(animateOnTap);
        var holdAnim = TryParseAnimationSpec(
            tapAnimSpec, out var holdKind, out var holdTo, out var holdMs, out var holdOpacity);
        // TouchBehavior PressedScale (< 1) / PressedOpacity: hold while pressed.
        // AnimationBehavior Anim scalePulse (to >= 1) / fadePulse: full pulse on release, then dispatch.
        var kindNorm = holdKind.TrimStart('#').ToLowerInvariant();
        var holdScaleFade = holdAnim && (
            holdOpacity is not null
            || ((kindNorm is "scalepulse" or "scaleto") && holdTo < 0.999));
        if (hasPressedOpacity)
        {
            holdOpacity = pressedOpacity;
            holdScaleFade = true;
            if (!holdAnim)
            {
                holdKind = "";
                holdTo = 1.0;
            }
        }
        var holdColorRotation = hasPressedFill || hasPressedRotation;
        var holdWhilePressed = holdScaleFade || holdColorRotation;
        var chromeMs = pressAnimationMs > 0
            ? pressAnimationMs
            : (holdScaleFade ? holdMs : 250);
        if (holdScaleFade && holdMs > 0 && pressAnimationMs <= 0)
            chromeMs = holdMs;
        var idleOpacity = target.Opacity;
        var isHoldingPress = false;
        // HOST_PARITY: ButtonPressedChrome — a click is shorter than a frame, so keep the
        // pressed fill long enough to flash before the MVU rebuild.
        const int minPressFlashMs = 140;
        var pressStartedUtc = DateTime.MinValue;
        var flashingPress = false;

        void ApplyHoverChrome(bool on)
        {
            if ((isHoldingPress || flashingPress) && holdColorRotation)
                return;
            var idle = LiveEditMark.GetTapIdleBrush(target) ?? idleBackground;
            var hover = LiveEditMark.GetTapHoverBrush(target) ?? hoverBackground;
            target.Background = on ? hover : idle;
            if (!hasHoverScale || holdWhilePressed && isHoldingPress)
                return;
            target.RenderTransformOrigin =
                new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
            var st = EnsureScaleTransform(target);
            st.ScaleX = on ? hoveredScale : 1.0;
            st.ScaleY = on ? hoveredScale : 1.0;
        }

        async Task ApplyColorRotationPressAsync()
        {
            try
            {
                await Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    if (_isClosed) return;
                    target.RenderTransformOrigin =
                        new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
                    if (hasPressedFill)
                        target.Background = activePressedFill; // already painted on press
                    if (hasPressedRotation)
                    {
                        var rt = EnsureRotateTransform(target);
                        await AnimateRotationAsync(target, rt.Angle, pressedRotation, chromeMs)
                            .ConfigureAwait(true);
                    }
                }).ConfigureAwait(false);
            }
            catch
            {
                // Chrome only.
            }
        }

        async Task RestoreColorRotationAsync()
        {
            try
            {
                await Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    if (_isClosed) return;
                    if (hasPressedRotation)
                    {
                        var rt = EnsureRotateTransform(target);
                        await AnimateRotationAsync(target, rt.Angle, 0, chromeMs)
                            .ConfigureAwait(true);
                    }
                    var idle = LiveEditMark.GetTapIdleBrush(target) ?? idleBackground;
                    var hover = LiveEditMark.GetTapHoverBrush(target) ?? hoverBackground;
                    target.Background = target.IsPointerOver ? hover : idle;
                }).ConfigureAwait(false);
            }
            catch
            {
                // Chrome only.
            }
        }

        target.PointerEntered += (_, _) =>
        {
            if (!longPressFired && !isHoldingPress)
                ApplyHoverChrome(true);
        };
        target.PointerExited += (_, _) =>
        {
            if (longPressCts is null && !isHoldingPress && !flashingPress)
                ApplyHoverChrome(false);
        };

        void OnPressed(object? _, PointerPressedEventArgs e)
        {
            // HOST_PARITY: WidgetEnabled — enabled: false ignores the tap.
            if (!target.IsEnabled)
                return;
            var pt = e.GetCurrentPoint(target);
            if (!pt.Properties.IsLeftButtonPressed &&
                e.Pointer.Type != PointerType.Touch &&
                e.Pointer.Type != PointerType.Pen)
                return;

            e.Handled = true;
            e.Pointer.Capture(target);
            longPressFired = false;
            longPressCts?.Cancel();
            longPressCts?.Dispose();
            longPressCts = null;
            pressStartedUtc = DateTime.UtcNow;
            flashingPress = true;
            if (hasPressedFill)
                target.Background = activePressedFill;

            if (holdWhilePressed)
            {
                isHoldingPress = true;
                idleOpacity = target.Opacity <= 0 ? 1.0 : target.Opacity;
                if (hasPressedOpacity && holdOpacity is double pressOpacity)
                    target.Opacity = pressOpacity;
                if (holdColorRotation)
                    _ = ApplyColorRotationPressAsync();
                if (holdScaleFade)
                    _ = ApplyPressedVisualAsync(target, holdKind, holdTo, chromeMs, holdOpacity);
                else if (hasHoverScale && !holdColorRotation)
                {
                    target.RenderTransformOrigin =
                        new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
                    var st = EnsureScaleTransform(target);
                    st.ScaleX = hoveredScale;
                    st.ScaleY = hoveredScale;
                }
            }
            else
            {
                target.Background = activePressedFill;
                if (hasHoverScale)
                {
                    target.RenderTransformOrigin =
                        new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
                    var st = EnsureScaleTransform(target);
                    st.ScaleX = hoveredScale;
                    st.ScaleY = hoveredScale;
                }
            }

            if (onLongPress is null)
                return;

            var cts = new CancellationTokenSource();
            longPressCts = cts;
            _ = Dispatcher.UIThread.InvokeAsync(async () =>
            {
                try
                {
                    await Task.Delay(longPressMs, cts.Token).ConfigureAwait(true);
                    if (cts.IsCancellationRequested || _isClosed) return;
                    longPressFired = true;
                    if (onLongPress is StBlock lpBlock)
                        EnqueueMvuWork(() => lpBlock.Value());
                    else if (onLongPress is Action lpAction)
                        EnqueueMvuWork(lpAction);
                }
                catch (OperationCanceledException)
                {
                }
            });
        }

        void CancelLongPress()
        {
            longPressCts?.Cancel();
            longPressCts?.Dispose();
            longPressCts = null;
        }

        void OnReleased(object? _, PointerReleasedEventArgs e)
        {
            if (!target.IsEnabled)
                return;
            CancelLongPress();
            if (e.InitialPressMouseButton != Avalonia.Input.MouseButton.Left &&
                e.Pointer.Type != PointerType.Touch &&
                e.Pointer.Type != PointerType.Pen)
            {
                e.Handled = true;
                return;
            }

            e.Pointer.Capture(null);

            // Long-press already consumed this gesture — skip the normal tap.
            if (longPressFired)
            {
                longPressFired = false;
                isHoldingPress = false;
                if (holdColorRotation)
                    _ = RestoreColorRotationAsync();
                else
                    ApplyHoverChrome(target.IsPointerOver);
                e.Handled = true;
                return;
            }

            void DispatchTap()
            {
                if (LiveEditBlocksWidgetTap)
                    return;
                if (onTap is StBlock tapBlock)
                    EnqueueMvuWork(() => tapBlock.Value());
                else if (onTap is Action action)
                    EnqueueMvuWork(action);
            }

            async Task WaitForPressFlashAsync()
            {
                var elapsed = pressStartedUtc == DateTime.MinValue
                    ? minPressFlashMs
                    : (int)(DateTime.UtcNow - pressStartedUtc).TotalMilliseconds;
                var remain = minPressFlashMs - elapsed;
                if (remain > 0)
                    await Task.Delay(remain).ConfigureAwait(true);
            }

            if (holdWhilePressed && isHoldingPress)
            {
                isHoldingPress = false;
                // Release: keep the pressed flash visible, restore idle chrome, then dispatch.
                _ = Task.Run(async () =>
                {
                    await WaitForPressFlashAsync().ConfigureAwait(true);
                    if (holdColorRotation)
                        await RestoreColorRotationAsync().ConfigureAwait(true);
                    if (holdScaleFade)
                    {
                        await RestoreIdleVisualAsync(target, holdKind, chromeMs, idleOpacity)
                            .ConfigureAwait(true);
                    }
                    if (!_isClosed)
                    {
                        await Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            if (_isClosed) return;
                            flashingPress = false;
                            ApplyHoverChrome(target.IsPointerOver);
                            DispatchTap();
                        });
                    }
                });
            }
            else if (animateOnTap is not null && !holdWhilePressed)
            {
                ApplyHoverChrome(target.IsPointerOver);
                // Non-hold kinds (slideUp/slideDown): finish pulse before MVU rebuild.
                _ = PlayWidgetAnimationThen(target, tapAnimSpec, DispatchTap);
            }
            else
            {
                _ = Task.Run(async () =>
                {
                    await WaitForPressFlashAsync().ConfigureAwait(true);
                    if (_isClosed) return;
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        if (_isClosed) return;
                        flashingPress = false;
                        ApplyHoverChrome(target.IsPointerOver);
                        DispatchTap();
                    });
                });
            }
            e.Handled = true;
        }

        // Tunnel + handledEventsToo so Label/text children cannot swallow the press
        // (needed for LongPressCommand on layout wrappers).
        target.AddHandler(InputElement.PointerPressedEvent, OnPressed,
            RoutingStrategies.Tunnel, handledEventsToo: true);
        target.AddHandler(InputElement.PointerReleasedEvent, OnReleased,
            RoutingStrategies.Tunnel, handledEventsToo: true);
        target.PointerCaptureLost += (_, _) =>
        {
            CancelLongPress();
            isHoldingPress = false;
            if (holdColorRotation)
                _ = RestoreColorRotationAsync();
            else
                ApplyHoverChrome(false);
            if (holdScaleFade)
                _ = RestoreIdleVisualAsync(target, holdKind, chromeMs, idleOpacity);
        };
    }

    private async Task PlayWidgetAnimationThen(Control target, object? spec, Action then)
    {
        try
        {
            await PlayWidgetAnimation(target, spec).ConfigureAwait(true);
        }
        catch
        {
            // Still dispatch so taps are not lost if animation fails.
        }

        if (!_isClosed)
            then();
    }

    private static IBrush DarkenBrush(IBrush brush, double amount)
    {
        if (brush is not SolidColorBrush scb)
            return brush;
        var c = scb.Color;
        byte Darken(byte channel) => (byte)Math.Clamp((int)(channel * (1.0 - amount)), 0, 255);
        return new SolidColorBrush(Color.FromArgb(c.A, Darken(c.R), Darken(c.G), Darken(c.B)));
    }

    private static void ApplyStackAlignment(StackPanel sp, StWidgetNode node, bool isVertical)
    {
        var raw = GetProp(node, "alignment") is StSymbol sym
            ? sym.Name
            : GetProp(node, "alignment")?.ToString()?.TrimStart('#');
        if (string.IsNullOrWhiteSpace(raw)) return;

        if (isVertical)
        {
            sp.HorizontalAlignment = raw.ToLowerInvariant() switch
            {
                "leading" or "start" or "left" => HorizontalAlignment.Left,
                "center" => HorizontalAlignment.Center,
                "trailing" or "end" or "right" => HorizontalAlignment.Right,
                "stretch" => HorizontalAlignment.Stretch,
                _ => sp.HorizontalAlignment
            };
        }
        else
        {
            // Main-axis for HorizontalStack: left/center/right pack the row.
            // Cross-axis: top/bottom; bare #center also centers vertically.
            switch (raw.ToLowerInvariant())
            {
                case "leading" or "start" or "left":
                    sp.HorizontalAlignment = HorizontalAlignment.Left;
                    break;
                case "center":
                    sp.HorizontalAlignment = HorizontalAlignment.Center;
                    sp.VerticalAlignment = VerticalAlignment.Center;
                    break;
                case "trailing" or "end" or "right":
                    sp.HorizontalAlignment = HorizontalAlignment.Right;
                    break;
                case "stretch" or "fill":
                    sp.HorizontalAlignment = HorizontalAlignment.Stretch;
                    break;
                case "top":
                    sp.VerticalAlignment = VerticalAlignment.Top;
                    break;
                case "bottom":
                    sp.VerticalAlignment = VerticalAlignment.Bottom;
                    break;
            }
        }
    }

    private sealed class NativeDispatchBlock : StBlock
    {
        private readonly Action<object?> _onDispatch;
        public NativeDispatchBlock(SmalltalkInterpreter interp, Action<object?> onDispatch)
            : base(new List<string> { "msg" }, "", new Dictionary<string, object?>(), interp)
            => _onDispatch = onDispatch;

        public override object? Value(params object?[] args)
        {
            _onDispatch(args.ElementAtOrDefault(0));
            return null;
        }
    }
}
