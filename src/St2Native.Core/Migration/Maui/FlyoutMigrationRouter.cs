using System.Text.RegularExpressions;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Classifies each MAUI <c>FlyoutPage</c> before promotion.
/// <see cref="FlyoutMigrationMode.Deterministic"/> is a closed menu/detail page the
/// existing emitter can lower. Anything that needs platform files, custom handlers,
/// or a judgment call is <see cref="FlyoutMigrationMode.FlyoutAgent"/>.
/// </summary>
public static class FlyoutMigrationRouter
{
    private static readonly HashSet<string> SupportedElements = new(StringComparer.Ordinal)
    {
        "VerticalStackLayout", "HorizontalStackLayout", "StackLayout", "ScrollView",
        "Frame", "Border", "Label", "Button", "Entry", "Editor", "Switch",
        "CollectionView", "ListView", "Image", "BoxView", "Grid", "ContentPage"
    };

    private static readonly HashSet<string> StockPlatformFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "MainActivity.cs", "MainApplication.cs", "AppDelegate.cs", "Program.cs",
        "AndroidManifest.xml", "Info.plist", "Entitlements.plist",
        "App.xaml", "App.xaml.cs", "LaunchScreen.storyboard"
    };

    private static readonly (string Token, string Code, string Message)[] EscalationTokens =
    [
        ("ConfigureMauiHandlers", "maui-handler",
            "ConfigureMauiHandlers registers a MAUI handler. The deterministic path does not copy handlers."),
        ("IMauiContext", "maui-handler",
            "IMauiContext is a MAUI handler hook and has no SmallSharp equivalent."),
        ("FlyoutViewHandler", "maui-handler",
            "A custom FlyoutViewHandler is not mapped onto SplitView."),
        ("DependencyService", "dependency-service",
            "DependencyService needs a static smallsharp.interop.json mapping and platform extension files."),
        ("Geolocation", "os-api", "Geolocation is an OS API and needs a platform extension."),
        ("Microsoft.Maui.Devices", "os-api", "Microsoft.Maui.Devices is an OS API and needs a platform extension."),
        ("Microsoft.Maui.ApplicationModel", "os-api", "Microsoft.Maui.ApplicationModel is an OS API and needs a platform extension."),
        ("DeviceInfo", "os-api", "DeviceInfo is an OS API and needs a platform extension."),
        ("DeviceDisplay", "os-api", "DeviceDisplay is an OS API and needs a platform extension."),
        ("Connectivity", "os-api", "Connectivity is an OS API and needs a platform extension."),
        ("Battery", "os-api", "Battery is an OS API and needs a platform extension."),
        ("Sensors.", "os-api", "Sensor APIs need a platform extension.")
    ];

    public static FlyoutRouteDecision Classify(MauiProjectInfo project)
    {
        var flyouts = project.Pages.Where(p => p.IsFlyoutPage).ToList();
        if (flyouts.Count == 0)
        {
            return new FlyoutRouteDecision(
                FlyoutMigrationMode.Deterministic,
                Array.Empty<FlyoutRouteReason>(),
                AppliesToFlyout: false);
        }

        var reasons = new List<FlyoutRouteReason>();
        if (flyouts.Count > 1)
        {
            reasons.Add(Block(
                "multiple-flyouts",
                project.RootDirectory,
                $"The project has {flyouts.Count} FlyoutPage roots. The deterministic migrator emits one MigratedFlyoutApp."));
        }

        foreach (var page in flyouts)
            ClassifyPage(project, page, reasons);

        ClassifyProject(project, reasons);

        var blocked = reasons.Any(r => r.BlocksDeterministic);
        var mode = blocked ? FlyoutMigrationMode.FlyoutAgent : FlyoutMigrationMode.Deterministic;
        if (!blocked)
        {
            reasons.Insert(0, new FlyoutRouteReason(
                "standard-flyout",
                flyouts[0].XamlFilePath,
                "Standard FlyoutPage: Flyout and Detail are present, IsPresented binds to IsFlyoutOpen, menu selection is a property update, and every control is a built-in SmallSharp widget.",
                BlocksDeterministic: false));
        }

        return new FlyoutRouteDecision(mode, reasons, AppliesToFlyout: true);
    }

    private static void ClassifyPage(MauiProjectInfo project, MauiPageInfo page, List<FlyoutRouteReason> reasons)
    {
        var xamlRel = Rel(project, page.XamlFilePath);

        if (page.FlyoutContent is null || page.DetailContent is null)
        {
            reasons.Add(Block(
                "flyout-shape",
                xamlRel,
                "FlyoutPage is missing FlyoutPage.Flyout or FlyoutPage.Detail, so the menu and detail slots are not both known."));
        }

        ClassifyPresented(page, xamlRel, reasons);
        ClassifySelection(page, xamlRel, reasons);
        ClassifyWidgets(page, reasons);
        ClassifyXamlText(page, xamlRel, reasons);
        ClassifyCommands(page, reasons);
        ClassifyCodeBehind(project, page, reasons);
    }

    private static void ClassifyPresented(MauiPageInfo page, string xamlRel, List<FlyoutRouteReason> reasons)
    {
        var hasOpenFlag = page.ViewModel?.Properties.Any(p =>
            p.Key.Equals("isFlyoutOpen", StringComparison.Ordinal) &&
            (p.TypeName.Contains("bool", StringComparison.OrdinalIgnoreCase) ||
             p.SmallSharpDefault is "true" or "false")) == true;

        if (string.IsNullOrWhiteSpace(page.IsPresentedExpression))
        {
            reasons.Add(Block(
                "is-presented",
                xamlRel,
                "FlyoutPage.IsPresented is not set. Deterministic routing needs IsPresented bound to the boolean IsFlyoutOpen state."));
            return;
        }

        if (!MauiXamlParser.TryParseBinding(page.IsPresentedExpression, out var binding))
        {
            reasons.Add(Block(
                "is-presented",
                xamlRel,
                $"IsPresented is '{page.IsPresentedExpression}', not a binding to boolean state."));
            return;
        }

        if (!binding.Path.Equals("IsFlyoutOpen", StringComparison.Ordinal))
        {
            reasons.Add(Block(
                "is-presented",
                xamlRel,
                $"IsPresented binds to '{binding.Path}'. The deterministic view reads #isFlyoutOpen."));
            return;
        }

        if (!hasOpenFlag)
        {
            reasons.Add(Block(
                "is-presented",
                page.ViewModel?.FilePath ?? xamlRel,
                "IsPresented binds to IsFlyoutOpen, but the ViewModel has no boolean IsFlyoutOpen property."));
        }
    }

    private static void ClassifySelection(MauiPageInfo page, string xamlRel, List<FlyoutRouteReason> reasons)
    {
        var commands = page.ViewModel?.Commands ?? new List<MauiCommandInfo>();
        var setsRoute = commands.Any(c => c.Operations.OfType<SetPropertyOp>().Any(op =>
            op.TargetKey is "route" or "page" or "selectedItem" or "selected"));
        var flyoutButtons = Walk(page.FlyoutContent)
            .Count(n => n.ElementName == "Button" && n.Bindings.ContainsKey("Command"));

        if (!setsRoute && flyoutButtons == 0)
        {
            reasons.Add(Block(
                "menu-selection",
                xamlRel,
                "The flyout has no menu command that selects a route. Deterministic routing needs item selection stored in the model."));
        }
    }

    private static void ClassifyWidgets(MauiPageInfo page, List<FlyoutRouteReason> reasons)
    {
        foreach (var node in Walk(page.FlyoutContent).Concat(Walk(page.DetailContent)))
        {
            if (node.HasItemTemplate)
            {
                reasons.Add(Block(
                    "item-template",
                    $"{node.SourceFile}:{node.Line}",
                    $"<{node.ElementName}> uses an ItemTemplate. Custom row templates are not a closed widget mapping."));
            }

            if (string.IsNullOrEmpty(node.ElementName) || SupportedElements.Contains(node.ElementName))
                continue;

            reasons.Add(Block(
                "unsupported-widget",
                $"{node.SourceFile}:{node.Line}",
                $"<{node.ElementName}> is not a built-in SmallSharp widget, so the parser, desktop SplitView host, and native emitters cannot render it as authored."));
        }
    }

    private static void ClassifyXamlText(MauiPageInfo page, string xamlRel, List<FlyoutRouteReason> reasons)
    {
        if (!File.Exists(page.XamlFilePath))
            return;

        var text = File.ReadAllText(page.XamlFilePath);
        if (text.Contains("Converter", StringComparison.Ordinal) &&
            text.Contains("Binding", StringComparison.Ordinal))
        {
            reasons.Add(Block(
                "converter",
                xamlRel,
                "A binding converter is present. Converters are not lowered into Smalltalk."));
        }

        if (text.Contains("RelativeSource", StringComparison.Ordinal) ||
            text.Contains("x:Reference", StringComparison.Ordinal) ||
            text.Contains("MultiBinding", StringComparison.Ordinal))
        {
            reasons.Add(Block(
                "ambiguous-binding",
                xamlRel,
                "A RelativeSource, x:Reference, or MultiBinding is ambiguous for the deterministic MVU model."));
        }

        if (text.Contains("OnPlatform", StringComparison.Ordinal) ||
            text.Contains("OnIdiom", StringComparison.Ordinal))
        {
            reasons.Add(Block(
                "platform-xaml",
                xamlRel,
                "OnPlatform or OnIdiom markup is platform-specific XAML and needs the Flyout Migration Agent."));
        }
    }

    private static void ClassifyCommands(MauiPageInfo page, List<FlyoutRouteReason> reasons)
    {
        foreach (var cmd in page.ViewModel?.Commands ?? new List<MauiCommandInfo>())
        {
            var at = string.IsNullOrEmpty(cmd.SourceFile) ? cmd.MethodName : $"{cmd.SourceFile}:{cmd.Line}";
            if (cmd.IsAsync)
            {
                reasons.Add(Block(
                    "async-command",
                    at,
                    $"Command '{cmd.CommandName}' is async. Multi-step async transitions are not a single deterministic model update."));
            }

            foreach (var op in cmd.Operations)
            {
                switch (op)
                {
                    case UnsupportedStatementOp unsupported:
                        reasons.Add(Block(
                            "imperative-handler",
                            at,
                            $"Command '{cmd.CommandName}' contains C# the migrator cannot lower ({unsupported.Reason}): {Trim(unsupported.RawCSharp)}"));
                        break;
                    case NativeChromeOp:
                        reasons.Add(Block(
                            "platform-call",
                            at,
                            $"Command '{cmd.CommandName}' calls platform chrome. That needs Platforms/*.st and smallsharp.interop.json, which the Flyout Migration Agent owns."));
                        break;
                    case HttpGetCmdOp:
                        reasons.Add(Block(
                            "state-machine",
                            at,
                            $"Command '{cmd.CommandName}' performs an HTTP request. That is a multi-step state transition."));
                        break;
                    case DelayCmdOp:
                        reasons.Add(Block(
                            "state-machine",
                            at,
                            $"Command '{cmd.CommandName}' schedules a delayed follow-up. That is a multi-step state transition."));
                        break;
                }
            }
        }
    }

    private static void ClassifyCodeBehind(MauiProjectInfo project, MauiPageInfo page, List<FlyoutRouteReason> reasons)
    {
        if (string.IsNullOrWhiteSpace(page.CodeBehindFilePath) || !File.Exists(page.CodeBehindFilePath))
            return;

        var rel = Rel(project, page.CodeBehindFilePath);
        var text = File.ReadAllText(page.CodeBehindFilePath);
        NoteLifecycle(text, rel, reasons);
        NoteDynamicNavigation(text, rel, reasons);

        foreach (Match m in Regex.Matches(text, @"private\s+(?:async\s+)?void\s+(?<name>On[A-Za-z0-9_]+)\s*\("))
        {
            var name = m.Groups["name"].Value;
            if (name is "OnAppearing" or "OnDisappearing" or "OnBackButtonPressed" or
                "OnNavigatedTo" or "OnNavigatedFrom" or "OnNavigating")
            {
                continue;
            }

            reasons.Add(Block(
                "code-behind-handler",
                rel,
                $"Code-behind handler '{name}' mutates UI outside update:model:."));
        }
    }

    private static void ClassifyProject(MauiProjectInfo project, List<FlyoutRouteReason> reasons)
    {
        if (project.UsesFlyoutChrome)
        {
            reasons.Add(Block(
                "platform-call",
                project.RootDirectory,
                "Flyout chrome is reached through DependencyService or ApplyStatusBar. Platform behavior belongs in Platforms/iOS, Android, macOS, and Windows extension files plus smallsharp.interop.json."));
        }

        foreach (var handler in project.RemovedMauiHandlers)
        {
            reasons.Add(Block(
                "maui-handler",
                "ConfigureMauiHandlers",
                $"Handler registration '{handler}' is a custom MAUI handler. It is not copied into the SmallSharp module."));
        }

        var csFiles = Directory.GetFiles(project.RootDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsIgnored(project.RootDirectory, f));

        foreach (var file in csFiles)
        {
            var rel = Rel(project, file);
            var text = File.ReadAllText(file);
            foreach (var (token, code, message) in EscalationTokens)
            {
                if (!text.Contains(token, StringComparison.Ordinal))
                    continue;
                if (reasons.Any(r => r.Code == code && r.Message == message))
                    continue;
                reasons.Add(Block(code, rel, message));
            }

            if (rel.StartsWith("Platforms/", StringComparison.OrdinalIgnoreCase))
                continue;

            if (file.EndsWith(".xaml.cs", StringComparison.OrdinalIgnoreCase) &&
                PageOwnsCodeBehind(project, file))
            {
                continue;
            }

            NoteLifecycle(text, rel, reasons);
            if (!IsAppEntry(file))
                NoteDynamicNavigation(text, rel, reasons);
        }

        foreach (var platformFile in project.PlatformFiles)
        {
            var name = Path.GetFileName(platformFile.Replace('\\', '/'));
            var normalized = platformFile.Replace('\\', '/');
            if (normalized.Contains("/Resources/", StringComparison.OrdinalIgnoreCase) ||
                normalized.Contains("/Assets/", StringComparison.OrdinalIgnoreCase) ||
                StockPlatformFileNames.Contains(name))
            {
                continue;
            }

            reasons.Add(Block(
                "custom-platform-file",
                normalized,
                "Custom platform file is not part of the stock MAUI template. Port it to a .ios.st, .android.st, .macos.st, or .win.st extension."));
        }
    }

    private static bool PageOwnsCodeBehind(MauiProjectInfo project, string file)
        => project.Pages.Any(p => string.Equals(p.CodeBehindFilePath, file, StringComparison.OrdinalIgnoreCase));

    private static bool IsAppEntry(string file)
    {
        var name = Path.GetFileName(file);
        return name.Equals("App.xaml.cs", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("MauiProgram.cs", StringComparison.OrdinalIgnoreCase);
    }

    private static void NoteLifecycle(string text, string rel, List<FlyoutRouteReason> reasons)
    {
        foreach (var name in new[] { "OnAppearing", "OnDisappearing", "OnBackButtonPressed", "OnNavigatedTo", "OnNavigatedFrom" })
        {
            if (!Regex.IsMatch(text, $@"\b{name}\b"))
                continue;
            if (reasons.Any(r => r.Code == "lifecycle" && r.Source == rel && r.Message.Contains(name, StringComparison.Ordinal)))
                continue;
            reasons.Add(Block(
                "lifecycle",
                rel,
                $"{name} is a lifecycle override. Back-stack and appear/disappear behavior belongs in update:model:, which the Flyout Migration Agent has to place."));
        }
    }

    private static void NoteDynamicNavigation(string text, string rel, List<FlyoutRouteReason> reasons)
    {
        // NavigationPage wrapping Detail for Mac Catalyst/tablet idioms is not dynamic navigation.
        if (Regex.IsMatch(text, @"\b(PushAsync|PopAsync|PopToRootAsync|InsertPageBefore)\b") ||
            Regex.IsMatch(text, @"\bnew\s+(ContentPage|FlyoutPage|TabbedPage)\b"))
        {
            if (reasons.Any(r => r.Code == "dynamic-navigation" && r.Source == rel))
                return;
            reasons.Add(Block(
                "dynamic-navigation",
                rel,
                "Pages are created or pushed imperatively. Deterministic routing keeps the active page in the model and swaps detail content in view:dispatch:."));
        }
    }

    private static IEnumerable<MauiXamlNode> Walk(MauiXamlNode? node)
    {
        if (node is null)
            yield break;
        yield return node;
        foreach (var child in node.Children)
        {
            foreach (var descendant in Walk(child))
                yield return descendant;
        }
    }

    private static FlyoutRouteReason Block(string code, string source, string message)
        => new(code, source, message, BlocksDeterministic: true);

    private static string Rel(MauiProjectInfo project, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return project.RootDirectory;
        try
        {
            return Path.GetRelativePath(project.RootDirectory, path);
        }
        catch
        {
            return path;
        }
    }

    private static bool IsIgnored(string root, string filePath)
    {
        var rel = Path.GetRelativePath(root, filePath).Replace('\\', '/');
        var segments = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Any(s =>
            s.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("obj", StringComparison.OrdinalIgnoreCase) ||
            s.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("Generated", StringComparison.OrdinalIgnoreCase) ||
            s.EndsWith("-SmallSharp", StringComparison.OrdinalIgnoreCase));
    }

    private static string Trim(string raw)
    {
        var oneLine = raw.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return oneLine.Length <= 160 ? oneLine : oneLine[..160] + "...";
    }
}
