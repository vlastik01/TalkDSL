using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using St2Native.Core.Ast;
using St2Native.Core.Designer;
using St2Native.Core.Interpreter;
using St2Native.Core.Workspace;

namespace TalkDSL.Studio.ViewModels;

public sealed record DesignerOutlineItem(
    string NodeId,
    string DisplayText,
    string Kind,
    bool IsContainer,
    Thickness IndentMargin,
    string TreePrefix,
    IBrush LabelForeground,
    DesignerWidgetNode Node);

public partial class VisualDesignerViewModel : ObservableObject
{
    private static readonly IBrush ContainerBrush = new SolidColorBrush(Color.Parse("#89DCEB"));
    private static readonly IBrush ControlBrush = new SolidColorBrush(Color.Parse("#CDD6F4"));

    private readonly SystemBrowserViewModel _browser;
    private readonly Stack<DesignerWidgetNode> _undoStack = new();
    private readonly Stack<DesignerWidgetNode> _redoStack = new();

    private bool _suppressInspectorUpdates;
    private bool _suppressAppSelectionReload;
    private StInstance? _previewInstance;

    public SmalltalkWorkspace Workspace => _browser.Workspace;

    public ObservableCollection<string> AvailableApps { get; } = new();
    public ObservableCollection<DesignerPaletteItem> LayoutPalette { get; } = new();
    public ObservableCollection<DesignerPaletteItem> ControlPalette { get; } = new();
    public ObservableCollection<DesignerOutlineItem> OutlineItems { get; } = new();
    public ObservableCollection<string> ModelKeys { get; } = new();
    public ObservableCollection<string> MessageSymbols { get; } = new();

    public ObservableCollection<string> ViewportPresets { get; } = new()
    {
        "Responsive (Auto)",
        "Phone (390x700)",
        "Tablet (768x640)",
        "Desktop (960x640)"
    };

    public ObservableCollection<string> AlignmentOptions { get; } = new()
    {
        "",
        "#leading",
        "#center",
        "#trailing",
        "#stretch",
        "#top",
        "#bottom"
    };

    public ObservableCollection<string> OrientationOptions { get; } = new()
    {
        "",
        "#vertical",
        "#horizontal"
    };

    [ObservableProperty] private string? selectedAppName;
    [ObservableProperty] private DesignerOutlineItem? selectedOutlineItem;
    [ObservableProperty] private string selectedViewportPreset = "Responsive (Auto)";
    [ObservableProperty] private bool isInteractiveMode;
    [ObservableProperty] private bool isDirty;
    [ObservableProperty] private bool canEditTree;
    [ObservableProperty] private bool isDynamicOverride;
    [ObservableProperty] private string designerBanner = "Select a SmalltalkMVUApp class to edit its view:dispatch: visually.";
    [ObservableProperty] private string generatedViewSource = string.Empty;
    [ObservableProperty] private string previewStateText = "Model: #{ }";
    [ObservableProperty] private bool canUndo;
    [ObservableProperty] private bool canRedo;
    [ObservableProperty] private string? selectedModelKey;
    [ObservableProperty] private string? selectedMessageSymbol;

    // Selected node inspector metadata & visibility flags
    [ObservableProperty] private bool hasSelectedNode;
    [ObservableProperty] private string selectedNodeHeader = "No widget selected";
    [ObservableProperty] private bool showTextProp;
    [ObservableProperty] private bool showIsOnProp;
    [ObservableProperty] private bool showFontProps;
    [ObservableProperty] private bool showPlaceholderProp;
    [ObservableProperty] private bool showItemsProp;
    [ObservableProperty] private bool showSourceProp;
    [ObservableProperty] private bool showOnTapProp;
    [ObservableProperty] private bool showOnChangeProp;
    [ObservableProperty] private bool showLayoutProps;
    [ObservableProperty] private bool showOrientationProp;
    [ObservableProperty] private bool showBreakpointProp;
    [ObservableProperty] private bool showElevationProp;
    [ObservableProperty] private bool showMinLengthProp;

    // Editable Smalltalk property expressions
    [ObservableProperty] private string propText = string.Empty;
    [ObservableProperty] private string propIsOn = string.Empty;
    [ObservableProperty] private string propFontSize = string.Empty;
    [ObservableProperty] private bool propBold;
    [ObservableProperty] private bool propItalic;
    [ObservableProperty] private string propColor = string.Empty;
    [ObservableProperty] private string propPlaceholder = string.Empty;
    [ObservableProperty] private string propItems = string.Empty;
    [ObservableProperty] private string propSource = string.Empty;
    [ObservableProperty] private bool propAspectFit;
    [ObservableProperty] private string propOnTap = string.Empty;
    [ObservableProperty] private string propOnChange = string.Empty;
    [ObservableProperty] private string propSpacing = string.Empty;
    [ObservableProperty] private string propPadding = string.Empty;
    [ObservableProperty] private string propAlignment = string.Empty;
    [ObservableProperty] private string propOrientation = string.Empty;
    [ObservableProperty] private string propBreakpoint = string.Empty;
    [ObservableProperty] private string propElevation = string.Empty;
    [ObservableProperty] private string propMinLength = string.Empty;
    [ObservableProperty] private string propBackgroundColor = string.Empty;
    [ObservableProperty] private string propForegroundColor = string.Empty;
    [ObservableProperty] private string propWidth = string.Empty;
    [ObservableProperty] private string propHeight = string.Empty;
    [ObservableProperty] private string propCornerRadius = string.Empty;
    [ObservableProperty] private string propOpacity = string.Empty;

    public DesignerWidgetNode? RootNode { get; private set; }
    public DesignerWidgetNode? SelectedNode => SelectedOutlineItem?.Node;
    public object? PreviewModel { get; private set; }

    public event Action? CanvasRefreshRequested;

    public VisualDesignerViewModel(SystemBrowserViewModel browser)
    {
        _browser = browser;
        foreach (var item in DesignerWidgetCatalog.Palette)
        {
            if (item.IsContainer) LayoutPalette.Add(item);
            else ControlPalette.Add(item);
        }
    }

    public void SyncFromWorkspace(string? preferredAppName = null)
    {
        var apps = Workspace.Classes
            .Where(IsMvuAppClass)
            .Select(c => c.Name)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var previous = preferredAppName ?? SelectedAppName;

        _suppressAppSelectionReload = true;
        AvailableApps.Clear();
        foreach (var app in apps)
            AvailableApps.Add(app);

        string? target = null;
        if (!string.IsNullOrWhiteSpace(previous) && apps.Contains(previous))
            target = previous;
        else if (!string.IsNullOrWhiteSpace(Workspace.LastResolvedSpec?.Definition.EntryClass) &&
                 apps.Contains(Workspace.LastResolvedSpec.Definition.EntryClass))
            target = Workspace.LastResolvedSpec.Definition.EntryClass;
        else
            target = apps.FirstOrDefault();

        SelectedAppName = target;
        _suppressAppSelectionReload = false;

        LoadSelectedAppFromSource();
    }

    public void OnBrowserClassSelected(ClassNode? cls)
    {
        if (cls is null || !IsMvuAppClass(cls)) return;
        if (string.Equals(SelectedAppName, cls.Name, StringComparison.Ordinal)) return;
        if (IsDirty) return; // Don't clobber unsaved visual edits while browsing other classes.

        if (!AvailableApps.Contains(cls.Name))
            AvailableApps.Add(cls.Name);

        SelectedAppName = cls.Name;
    }

    partial void OnSelectedAppNameChanged(string? value)
    {
        if (_suppressAppSelectionReload) return;
        LoadSelectedAppFromSource();
    }

    partial void OnSelectedViewportPresetChanged(string value)
        => CanvasRefreshRequested?.Invoke();

    partial void OnIsInteractiveModeChanged(bool value)
        => CanvasRefreshRequested?.Invoke();

    partial void OnSelectedOutlineItemChanged(DesignerOutlineItem? value)
    {
        LoadInspectorForNode(value?.Node);
        CanvasRefreshRequested?.Invoke();
    }

    public void SelectNodeById(string nodeId)
    {
        var match = OutlineItems.FirstOrDefault(i => i.NodeId == nodeId);
        if (match is not null)
            SelectedOutlineItem = match;
    }

    public (double? Width, double? Height) GetViewportBounds() => SelectedViewportPreset switch
    {
        "Phone (390x700)" => (390, 700),
        "Tablet (768x640)" => (768, 640),
        "Desktop (960x640)" => (960, 640),
        _ => (null, null)
    };

    [RelayCommand]
    public void ReloadFromSource()
    {
        LoadSelectedAppFromSource();
        _browser.StatusMessage = $"Visual Designer reloaded {SelectedAppName}>>view:dispatch: from .st source.";
    }

    [RelayCommand]
    public void ResetPreviewModel()
    {
        InitializePreviewModel();
        CanvasRefreshRequested?.Invoke();
    }

    public void DispatchInteractiveMessage(object? msg)
    {
        if (string.IsNullOrWhiteSpace(SelectedAppName) || _previewInstance is null) return;
        try
        {
            using (Workspace.Interpreter.Debugger.Suspend())
            {
                var next = Workspace.Interpreter.SendMessage(_previewInstance, "update:model:", msg, PreviewModel);
                var (nextModel, _) = StTransition.Unwrap(next);
                PreviewModel = nextModel;
                PreviewStateText = "Model: " + SmalltalkInterpreter.FormatValue(PreviewModel);
            }
            CanvasRefreshRequested?.Invoke();
        }
        catch (Exception ex)
        {
            PreviewStateText = $"Interactive update error: {ex.Message}";
        }
    }

    public void LoadSelectedAppFromSource()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        UpdateUndoRedoFlags();
        IsDirty = false;
        IsDynamicOverride = false;

        ModelKeys.Clear();
        MessageSymbols.Clear();

        if (string.IsNullOrWhiteSpace(SelectedAppName))
        {
            RootNode = null;
            CanEditTree = false;
            OutlineItems.Clear();
            SelectedOutlineItem = null;
            GeneratedViewSource = string.Empty;
            DesignerBanner = "No SmalltalkMVUApp subclass found in this workspace.";
            PreviewModel = null;
            PreviewStateText = "Model: nil";
            CanvasRefreshRequested?.Invoke();
            return;
        }

        var meta = ViewTreeParser.ExtractMvuMetadata(Workspace, SelectedAppName);
        foreach (var k in meta.ModelKeys) ModelKeys.Add(k);
        foreach (var m in meta.MessageSymbols) MessageSymbols.Add(m);
        SelectedModelKey = ModelKeys.FirstOrDefault();
        SelectedMessageSymbol = MessageSymbols.FirstOrDefault();

        InitializePreviewModel();

        var viewMethod = FindViewMethod(SelectedAppName, out bool inherited);
        if (viewMethod is null)
        {
            RootNode = DesignerWidgetCatalog.CreateDefault("VerticalStack");
            CanEditTree = true;
            DesignerBanner = $"{SelectedAppName} does not define view:dispatch: yet. Add widgets and click 'Apply & Save to .st' to create it.";
            RebuildOutline(RootNode.Id);
            RegenerateSourcePreview();
            CanvasRefreshRequested?.Invoke();
            return;
        }

        var parsed = ViewTreeParser.ParseApp(Workspace, SelectedAppName);
        if (!parsed.Success || parsed.Root is null)
        {
            RootNode = null;
            CanEditTree = false;
            IsDynamicOverride = parsed.IsDynamicOverride;
            OutlineItems.Clear();
            SelectedOutlineItem = null;
            GeneratedViewSource = viewMethod.RawSource;
            DesignerBanner = parsed.Error ?? "Could not parse view:dispatch: into a static widget tree.";
            CanvasRefreshRequested?.Invoke();
            return;
        }

        RootNode = parsed.Root;
        CanEditTree = true;
        var helperCount = ViewTreeEmitter.CollectMethodRoots(viewMethod.Selector, parsed.Root).Count - 1;
        DesignerBanner = inherited
            ? $"Showing inherited {viewMethod.ClassName}>>view:dispatch:. Saving will create an override on {SelectedAppName}."
            : helperCount > 0
                ? $"Editing {SelectedAppName}>>view:dispatch: and {helperCount} helper method{(helperCount == 1 ? "" : "s")}."
                : $"Editing {SelectedAppName}>>view:dispatch: (two-way synced with {Path.GetFileName(viewMethod.FilePath)}).";

        RebuildOutline(RootNode.Id);
        RegenerateSourcePreview();
        CanvasRefreshRequested?.Invoke();
    }

    [RelayCommand]
    public void ReplaceWithEditableRoot()
    {
        if (string.IsNullOrWhiteSpace(SelectedAppName)) return;
        RootNode = DesignerWidgetCatalog.CreateDefault("VerticalStack");
        RootNode.Children.Add(DesignerWidgetCatalog.CreateDefault("Label"));
        CanEditTree = true;
        IsDynamicOverride = false;
        IsDirty = true;
        DesignerBanner = $"Created fresh editable root for {SelectedAppName}>>view:dispatch: (unsaved).";
        RebuildOutline(RootNode.Id);
        RegenerateSourcePreview();
        CanvasRefreshRequested?.Invoke();
    }

    [RelayCommand]
    public void AddWidget(string? kind)
    {
        if (string.IsNullOrWhiteSpace(kind) || string.IsNullOrWhiteSpace(SelectedAppName)) return;

        if (RootNode is null)
        {
            RootNode = DesignerWidgetCatalog.CreateDefault(kind);
            CanEditTree = true;
            IsDynamicOverride = false;
            IsDirty = true;
            RebuildOutline(RootNode.Id);
            RegenerateSourcePreview();
            CanvasRefreshRequested?.Invoke();
            return;
        }

        var target = SelectedNode ?? RootNode;
        if (target.IsMethodLink && target.Children.Count > 0)
            target = target.Children[0];
        if (target.IsScreenMatch)
        {
            _browser.StatusMessage = "Select a screen's stack, then add the widget.";
            return;
        }

        PushUndoSnapshot();
        var newNode = DesignerWidgetCatalog.CreateDefault(kind);

        if (target.IsContainer)
        {
            target.Children.Add(newNode);
        }
        else
        {
            var parent = RootNode.FindParentOf(target.Id);
            if (parent is not null)
            {
                var idx = parent.Children.FindIndex(c => c.Id == target.Id);
                parent.Children.Insert(idx + 1, newNode);
            }
            else
            {
                // Root itself is a leaf widget — wrap it in a VerticalStack.
                var wrapper = DesignerWidgetCatalog.CreateDefault("VerticalStack");
                wrapper.Children.Add(RootNode);
                wrapper.Children.Add(newNode);
                RootNode = wrapper;
            }
        }

        CommitMutation(selectNodeId: newNode.Id, $"Added {kind} widget.");
    }

    [RelayCommand]
    public void MoveSelectedUp()
    {
        if (RootNode is null || SelectedNode is null || SelectedNode.Id == RootNode.Id) return;
        var parent = RootNode.FindParentOf(SelectedNode.Id);
        if (parent is null) return;
        var idx = parent.Children.FindIndex(c => c.Id == SelectedNode.Id);
        if (idx <= 0) return;

        PushUndoSnapshot();
        var item = parent.Children[idx];
        parent.Children.RemoveAt(idx);
        parent.Children.Insert(idx - 1, item);
        CommitMutation(item.Id, $"Moved {item.Kind} up.");
    }

    [RelayCommand]
    public void MoveSelectedDown()
    {
        if (RootNode is null || SelectedNode is null || SelectedNode.Id == RootNode.Id) return;
        var parent = RootNode.FindParentOf(SelectedNode.Id);
        if (parent is null) return;
        var idx = parent.Children.FindIndex(c => c.Id == SelectedNode.Id);
        if (idx < 0 || idx >= parent.Children.Count - 1) return;

        PushUndoSnapshot();
        var item = parent.Children[idx];
        parent.Children.RemoveAt(idx);
        parent.Children.Insert(idx + 1, item);
        CommitMutation(item.Id, $"Moved {item.Kind} down.");
    }

    [RelayCommand]
    public void WrapSelectedIn(string? containerKind)
    {
        if (RootNode is null || SelectedNode is null || string.IsNullOrWhiteSpace(containerKind)) return;
        PushUndoSnapshot();

        var wrapper = DesignerWidgetCatalog.CreateDefault(containerKind);
        var target = SelectedNode;
        if (target.Id == RootNode.Id)
        {
            wrapper.Children.Add(RootNode);
            RootNode = wrapper;
        }
        else
        {
            var parent = RootNode.FindParentOf(target.Id);
            if (parent is null) return;
            var idx = parent.Children.FindIndex(c => c.Id == target.Id);
            parent.Children[idx] = wrapper;
            wrapper.Children.Add(target);
        }

        CommitMutation(wrapper.Id, $"Wrapped {target.Kind} in {containerKind}.");
    }

    [RelayCommand]
    public void DuplicateSelected()
    {
        if (RootNode is null || SelectedNode is null || SelectedNode.Id == RootNode.Id) return;
        var parent = RootNode.FindParentOf(SelectedNode.Id);
        if (parent is null) return;

        PushUndoSnapshot();
        var idx = parent.Children.FindIndex(c => c.Id == SelectedNode.Id);
        var clone = SelectedNode.DeepClone(preserveIds: false);
        parent.Children.Insert(idx + 1, clone);
        CommitMutation(clone.Id, $"Duplicated {clone.Kind}.");
    }

    [RelayCommand]
    public void DeleteSelected()
    {
        if (RootNode is null || SelectedNode is null) return;
        if (SelectedNode.Id == RootNode.Id)
        {
            _browser.StatusMessage = "Cannot delete the root widget. Replace or add children instead.";
            return;
        }
        if (SelectedNode.IsMethodLink || SelectedNode.IsScreenMatch)
        {
            _browser.StatusMessage = "That node is the screen structure. Edit the widgets inside it.";
            return;
        }

        var parent = RootNode.FindParentOf(SelectedNode.Id);
        if (parent is null) return;

        PushUndoSnapshot();
        var removedKind = SelectedNode.Kind;
        parent.Children.RemoveAll(c => c.Id == SelectedNode.Id);
        CommitMutation(parent.Id, $"Deleted {removedKind}.");
    }

    [RelayCommand]
    public void Undo()
    {
        if (_undoStack.Count == 0 || RootNode is null) return;
        _redoStack.Push(RootNode.DeepClone(preserveIds: true));
        RootNode = _undoStack.Pop();
        IsDirty = true;
        UpdateUndoRedoFlags();
        RebuildOutline(SelectedNode?.Id ?? RootNode.Id);
        RegenerateSourcePreview();
        CanvasRefreshRequested?.Invoke();
    }

    [RelayCommand]
    public void Redo()
    {
        if (_redoStack.Count == 0 || RootNode is null) return;
        _undoStack.Push(RootNode.DeepClone(preserveIds: true));
        RootNode = _redoStack.Pop();
        IsDirty = true;
        UpdateUndoRedoFlags();
        RebuildOutline(SelectedNode?.Id ?? RootNode.Id);
        RegenerateSourcePreview();
        CanvasRefreshRequested?.Invoke();
    }

    [RelayCommand]
    public void BindTextToSelectedModelKey()
    {
        if (SelectedNode is null || string.IsNullOrWhiteSpace(SelectedModelKey)) return;
        if (SelectedNode.Kind == "ListView")
        {
            PropItems = $"(model at: #{SelectedModelKey})";
            return;
        }

        PropText = SelectedNode.Kind == "Label"
            ? $"('{ToTitleLabel(SelectedModelKey)}: ', (model at: #{SelectedModelKey}) asString)"
            : $"(model at: #{SelectedModelKey}) asString";
    }

    [RelayCommand]
    public void BindItemsToSelectedModelKey()
    {
        if (SelectedNode is null || string.IsNullOrWhiteSpace(SelectedModelKey)) return;
        PropItems = $"(model at: #{SelectedModelKey})";
    }

    [RelayCommand]
    public void BindIsOnToSelectedModelKey()
    {
        if (SelectedNode is null || string.IsNullOrWhiteSpace(SelectedModelKey)) return;
        PropIsOn = $"(model at: #{SelectedModelKey})";
    }

    [RelayCommand]
    public void WireOnTapToSelectedMessage()
    {
        if (SelectedNode is null) return;
        var sym = !string.IsNullOrWhiteSpace(SelectedMessageSymbol) ? SelectedMessageSymbol : "action";
        PropOnTap = $"[ dispatch value: #{sym} ]";
    }

    [RelayCommand]
    public void WireOnChangeToSelectedModelKey()
    {
        if (SelectedNode is null) return;
        var key = !string.IsNullOrWhiteSpace(SelectedModelKey) ? SelectedModelKey : "text";
        var setterSym = "set" + char.ToUpperInvariant(key[0]) + (key.Length > 1 ? key[1..] : "");
        PropOnChange = $"[ :val | dispatch value: #{{ #type -> #{setterSym}. #value -> val }} ]";
    }

    [RelayCommand]
    public void ApplyToSource()
    {
        if (RootNode is null || string.IsNullOrWhiteSpace(SelectedAppName)) return;

        var targetClass = Workspace.Classes.FirstOrDefault(c => c.Name == SelectedAppName);
        if (targetClass is null)
        {
            _browser.StatusMessage = $"Class '{SelectedAppName}' not found in workspace.";
            return;
        }

        RegenerateSourcePreview();
        var roots = ViewTreeEmitter.CollectMethodRoots("view:dispatch:", RootNode);
        var updates = new List<(St2Native.Core.Ast.MethodNode Method, string Source)>();
        foreach (var (selector, node) in roots)
        {
            var method = ViewTreeParser.FindInstanceMethod(Workspace, SelectedAppName, selector);
            if (method is null || !string.Equals(method.ClassName, SelectedAppName, StringComparison.Ordinal))
                continue;
            updates.Add((method, ViewTreeEmitter.EmitMethod(method, node)));
        }

        var selectedIdBeforeSave = SelectedNode?.Id;
        if (updates.Count > 0)
        {
            try
            {
                Workspace.SaveMethodSources(updates);
            }
            catch (InvalidOperationException ex)
            {
                _browser.StatusMessage = ex.Message;
                return;
            }
        }
        else
        {
            var (ok, _, err) = Workspace.CreateMethod(targetClass, GeneratedViewSource);
            if (!ok)
            {
                _browser.StatusMessage = err ?? $"Failed to create {SelectedAppName}>>view:dispatch:.";
                return;
            }
        }

        IsDirty = false;
        _browser.RefreshProjectsAndPackages(
            preferredClassName: SelectedAppName,
            keepClassDefinitionMode: false,
            preferredProtocol: "ui-views",
            preferredSelector: "view:dispatch:");
        _browser.RefreshPreviews();

        // Reload cleanly from saved source while preserving focus.
        LoadSelectedAppFromSource();
        if (selectedIdBeforeSave is not null && OutlineItems.Count > 0)
            SelectedOutlineItem = OutlineItems.FirstOrDefault();

        _browser.StatusMessage = $"Saved {SelectedAppName}>>view:dispatch: from Visual Designer & rebuilt native targets.";
    }

    // Inspector property change handlers -> push updates immediately to SelectedNode
    partial void OnPropTextChanged(string value) => ApplyPropEdit("text", value);
    partial void OnPropIsOnChanged(string value) => ApplyPropEdit("isOn", value);
    partial void OnPropFontSizeChanged(string value) => ApplyPropEdit("fontSize", value);
    partial void OnPropBoldChanged(bool value) => ApplyFlagEdit("bold", value);
    partial void OnPropItalicChanged(bool value) => ApplyFlagEdit("italic", value);
    partial void OnPropColorChanged(string value) => ApplyPropEdit("color", value);
    partial void OnPropPlaceholderChanged(string value) => ApplyPropEdit("placeholder", value);
    partial void OnPropItemsChanged(string value) => ApplyPropEdit("items", value);
    partial void OnPropSourceChanged(string value) => ApplyPropEdit("source", value);
    partial void OnPropAspectFitChanged(bool value) => ApplyFlagEdit("aspectFit", value);
    partial void OnPropOnTapChanged(string value) => ApplyPropEdit("onTap", value);
    partial void OnPropOnChangeChanged(string value) => ApplyPropEdit("onChange", value);
    partial void OnPropSpacingChanged(string value) => ApplyPropEdit("spacing", value);
    partial void OnPropPaddingChanged(string value) => ApplyPropEdit("padding", value);
    partial void OnPropAlignmentChanged(string value) => ApplyPropEdit("alignment", value);
    partial void OnPropOrientationChanged(string value) => ApplyPropEdit("orientation", value);
    partial void OnPropBreakpointChanged(string value) => ApplyPropEdit("breakpoint", value);
    partial void OnPropElevationChanged(string value) => ApplyPropEdit("elevation", value);
    partial void OnPropMinLengthChanged(string value) => ApplyPropEdit("minLength", value);
    partial void OnPropBackgroundColorChanged(string value) => ApplyPropEdit("backgroundColor", value);
    partial void OnPropForegroundColorChanged(string value) => ApplyPropEdit("foregroundColor", value);
    partial void OnPropWidthChanged(string value) => ApplyPropEdit("width", value);
    partial void OnPropHeightChanged(string value) => ApplyPropEdit("height", value);
    partial void OnPropCornerRadiusChanged(string value) => ApplyPropEdit("cornerRadius", value);
    partial void OnPropOpacityChanged(string value) => ApplyPropEdit("opacity", value);

    private void ApplyPropEdit(string key, string value)
    {
        if (_suppressInspectorUpdates || SelectedNode is null || RootNode is null) return;
        var existing = SelectedNode.GetProp(key) ?? string.Empty;
        var trimmed = value.Trim();
        if (string.Equals(existing, trimmed, StringComparison.Ordinal)) return;

        SelectedNode.SetOrRemoveProp(key, trimmed);
        IsDirty = true;
        RefreshOutlineTextOnly(SelectedNode.Id);
        RegenerateSourcePreview();
        CanvasRefreshRequested?.Invoke();
    }

    private void ApplyFlagEdit(string flag, bool enabled)
    {
        if (_suppressInspectorUpdates || SelectedNode is null || RootNode is null) return;
        if (SelectedNode.HasFlag(flag) == enabled) return;

        SelectedNode.SetFlag(flag, enabled);
        IsDirty = true;
        RegenerateSourcePreview();
        CanvasRefreshRequested?.Invoke();
    }

    private void LoadInspectorForNode(DesignerWidgetNode? node)
    {
        _suppressInspectorUpdates = true;
        try
        {
            HasSelectedNode = node is not null;
            if (node is null)
            {
                SelectedNodeHeader = "No widget selected";
                ShowTextProp = ShowIsOnProp = ShowFontProps = ShowPlaceholderProp = ShowItemsProp = ShowSourceProp =
                    ShowOnTapProp = ShowOnChangeProp = ShowLayoutProps = ShowOrientationProp =
                    ShowBreakpointProp = ShowElevationProp = ShowMinLengthProp = false;
                return;
            }

            var owner = string.IsNullOrEmpty(node.OwnerSelector) ? "" : node.OwnerSelector + " ";
            SelectedNodeHeader = $"{owner}{node.Kind}  (#{node.Id})";
            ShowTextProp = node.Kind is "Label" or "Button" or "TextField" or "Switch" or "CheckBox" or "SearchBar" or "RadioButton";
            ShowIsOnProp = node.Kind is "Switch" or "CheckBox";
            ShowFontProps = node.Kind is "Label";
            ShowPlaceholderProp = node.Kind is "TextField" or "SearchBar";
            ShowItemsProp = node.Kind is "ListView" or "Picker";
            ShowSourceProp = node.Kind is "Image" or "WebView";
            ShowOnTapProp = node.Kind is "Button";
            ShowOnChangeProp = node.Kind is "TextField" or "Switch" or "CheckBox" or "Slider" or "SearchBar";
            ShowLayoutProps = node.IsContainer || node.Kind is "ListView" or "Grid";
            ShowOrientationProp = node.Kind is "ScrollView";
            ShowBreakpointProp = node.Kind is "ResponsiveStack";
            ShowElevationProp = node.Kind is "Card";
            ShowMinLengthProp = node.Kind is "Spacer";

            PropText = node.GetProp("text") ?? string.Empty;
            PropIsOn = node.GetProp("isOn") ?? string.Empty;
            PropFontSize = node.GetProp("fontSize") ?? string.Empty;
            PropBold = node.HasFlag("bold");
            PropItalic = node.HasFlag("italic");
            PropColor = node.GetProp("color") ?? string.Empty;
            PropPlaceholder = node.GetProp("placeholder") ?? string.Empty;
            PropItems = node.GetProp("items") ?? string.Empty;
            PropSource = node.GetProp("source") ?? string.Empty;
            PropAspectFit = node.HasFlag("aspectFit");
            PropOnTap = node.GetProp("onTap") ?? string.Empty;
            PropOnChange = node.GetProp("onChange") ?? string.Empty;
            PropSpacing = node.GetProp("spacing") ?? string.Empty;
            PropPadding = node.GetProp("padding") ?? string.Empty;
            PropAlignment = node.GetProp("alignment") ?? string.Empty;
            PropOrientation = node.GetProp("orientation") ?? string.Empty;
            PropBreakpoint = node.GetProp("breakpoint") ?? string.Empty;
            PropElevation = node.GetProp("elevation") ?? string.Empty;
            PropMinLength = node.GetProp("minLength") ?? string.Empty;
            PropBackgroundColor = node.GetProp("backgroundColor") ?? string.Empty;
            PropForegroundColor = node.GetProp("foregroundColor") ?? string.Empty;
            PropWidth = node.GetProp("width") ?? string.Empty;
            PropHeight = node.GetProp("height") ?? string.Empty;
            PropCornerRadius = node.GetProp("cornerRadius") ?? string.Empty;
            PropOpacity = node.GetProp("opacity") ?? string.Empty;
        }
        finally
        {
            _suppressInspectorUpdates = false;
        }
    }

    private void CommitMutation(string selectNodeId, string status)
    {
        IsDirty = true;
        UpdateUndoRedoFlags();
        RebuildOutline(selectNodeId);
        RegenerateSourcePreview();
        CanvasRefreshRequested?.Invoke();
        _browser.StatusMessage = status + " Click 'Apply & Save to .st' (or Ctrl+S) to persist.";
    }

    private void PushUndoSnapshot()
    {
        if (RootNode is null) return;
        _undoStack.Push(RootNode.DeepClone(preserveIds: true));
        _redoStack.Clear();
        UpdateUndoRedoFlags();
    }

    private void UpdateUndoRedoFlags()
    {
        CanUndo = _undoStack.Count > 0;
        CanRedo = _redoStack.Count > 0;
    }

    private void RebuildOutline(string? selectNodeId)
    {
        OutlineItems.Clear();
        if (RootNode is not null)
            EmitOutlineSubtree(RootNode, depth: 0);

        var target = !string.IsNullOrWhiteSpace(selectNodeId)
            ? OutlineItems.FirstOrDefault(i => i.NodeId == selectNodeId)
            : null;
        SelectedOutlineItem = target ?? OutlineItems.FirstOrDefault();
    }

    private void RefreshOutlineTextOnly(string nodeId)
    {
        for (int i = 0; i < OutlineItems.Count; i++)
        {
            var cur = OutlineItems[i];
            if (cur.NodeId != nodeId) continue;
            var updated = cur with { DisplayText = cur.Node.GetOutlineSummary() };
            var wasSelected = SelectedOutlineItem?.NodeId == nodeId;
            OutlineItems[i] = updated;
            if (wasSelected)
            {
                _suppressInspectorUpdates = true;
                SelectedOutlineItem = updated;
                _suppressInspectorUpdates = false;
            }
            break;
        }
    }

    private void EmitOutlineSubtree(DesignerWidgetNode node, int depth)
    {
        OutlineItems.Add(new DesignerOutlineItem(
            NodeId: node.Id,
            DisplayText: node.GetOutlineSummary(),
            Kind: node.Kind,
            IsContainer: node.IsContainer,
            IndentMargin: new Thickness(Math.Max(0, depth - 1) * 14, 0, 0, 0),
            TreePrefix: depth == 0 ? string.Empty : "└ ",
            LabelForeground: node.IsContainer ? ContainerBrush : ControlBrush,
            Node: node));

        foreach (var child in node.Children)
            EmitOutlineSubtree(child, depth + 1);
    }

    private void RegenerateSourcePreview()
    {
        if (RootNode is null || string.IsNullOrWhiteSpace(SelectedAppName))
        {
            GeneratedViewSource = string.Empty;
            return;
        }
        var roots = ViewTreeEmitter.CollectMethodRoots("view:dispatch:", RootNode);
        GeneratedViewSource = string.Join(
            "\n\n",
            roots.Select(pair =>
            {
                var method = ViewTreeParser.FindInstanceMethod(Workspace, SelectedAppName, pair.Key);
                return method is null
                    ? ViewTreeEmitter.EmitViewMethod(SelectedAppName, pair.Value)
                    : ViewTreeEmitter.EmitMethod(method, pair.Value);
            }));
    }

    private void InitializePreviewModel()
    {
        _previewInstance = null;
        PreviewModel = null;
        if (string.IsNullOrWhiteSpace(SelectedAppName))
        {
            PreviewStateText = "Model: nil";
            return;
        }

        try
        {
            using (Workspace.Interpreter.Debugger.Suspend())
            {
                _previewInstance = Workspace.Interpreter.Instantiate(SelectedAppName);
                var rawInit = Workspace.Interpreter.SendMessage(_previewInstance, "init");
                var (model, _) = StTransition.Unwrap(rawInit);
                PreviewModel = model;
                PreviewStateText = "Model: " + SmalltalkInterpreter.FormatValue(PreviewModel);
            }
        }
        catch (Exception ex)
        {
            PreviewStateText = $"Init preview error: {ex.Message}";
        }
    }

    private MethodNode? FindViewMethod(string className, out bool inherited)
    {
        inherited = false;
        var visited = new HashSet<string>(StringComparer.Ordinal);
        string? curr = className;
        while (!string.IsNullOrWhiteSpace(curr) && visited.Add(curr))
        {
            var method = Workspace.AllMethods.FirstOrDefault(m =>
                m.ClassName == curr && !m.IsClassSide && m.Selector == "view:dispatch:");
            if (method is not null)
            {
                inherited = !string.Equals(curr, className, StringComparison.Ordinal);
                return method;
            }
            curr = Workspace.Classes.FirstOrDefault(c => c.Name == curr)?.SuperclassName;
        }
        return null;
    }

    private bool IsMvuAppClass(ClassNode cls)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = cls;
        while (current is not null && visited.Add(current.Name))
        {
            if (current.SuperclassName == "SmalltalkMVUApp") return true;
            if (string.IsNullOrWhiteSpace(current.SuperclassName)) return false;
            current = Workspace.Classes.FirstOrDefault(c => c.Name == current.SuperclassName);
        }
        return false;
    }

    private static string ToTitleLabel(string camel)
    {
        if (string.IsNullOrWhiteSpace(camel)) return "Value";
        return char.ToUpperInvariant(camel[0]) + (camel.Length > 1 ? camel[1..] : string.Empty);
    }
}
