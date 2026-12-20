using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Resolves MAUI <c>Video.Source</c> onto the node so the emitter writes <c>Video new source: '…'</c>.
/// Covers a URL attribute, <c>{StaticResource Key}</c> of a <c>UriVideoSource</c>, and a nested
/// <c>&lt;Video.Source&gt;&lt;ResourceVideoSource&gt;</c> whose Path is an <c>OnPlatform</c>
/// (the iOS / MacCatalyst file wins: Live runs on macOS).
/// </summary>
public static class MauiVideoHoister
{
    public static void Apply(MauiProjectInfo project)
    {
        foreach (var page in project.Pages)
        {
            var videos = new List<MauiXamlNode>();
            Collect(page.RootContent, videos);
            Collect(page.FlyoutContent, videos);
            Collect(page.DetailContent, videos);
            if (videos.Count == 0)
                continue;

            XDocument? doc = null;
            if (!string.IsNullOrWhiteSpace(page.XamlFilePath) && File.Exists(page.XamlFilePath))
            {
                try { doc = XDocument.Load(page.XamlFilePath, LoadOptions.SetLineInfo); }
                catch { doc = null; }
            }

            foreach (var node in videos)
            {
                if (node.Bindings.ContainsKey("Source"))
                    continue;
                if (node.Attributes.TryGetValue("Source", out var raw) && !string.IsNullOrWhiteSpace(raw))
                {
                    if (project.StyleCatalog is { } catalog && catalog.TryResolveResource(raw, out var resolved))
                        node.Attributes["Source"] = resolved;
                    continue;
                }

                var nested = doc is null ? null : NestedSource(doc, node.Line);
                if (!string.IsNullOrWhiteSpace(nested))
                    node.Attributes["Source"] = nested;
            }

            HoistTransport(page, videos);
            HoistResourceSelection(project, page, videos, doc);
            HoistSelectedItemBinding(page, videos);
            RemapSourceTriggers(page, videos);
        }
    }

    /// <summary>
    /// <c>SelectionChanged</c> handler that sets <c>video.Source = (UriVideoSource)Application.Current.Resources[key]</c>
    /// from the picked <c>x:String</c> (after its <c>.Replace(…)</c> chain): seed each row with the resolved URL.
    /// </summary>
    private static void HoistResourceSelection(
        MauiProjectInfo project, MauiPageInfo page, List<MauiXamlNode> videos, XDocument? doc)
    {
        if (doc is null || project.StyleCatalog is not { } catalog || page.ViewModel is not { } vm)
            return;
        var codeBehindPath = page.CodeBehindFilePath ?? (page.XamlFilePath + ".cs");
        if (!File.Exists(codeBehindPath))
            return;
        var code = File.ReadAllText(codeBehindPath);
        foreach (var video in videos)
        {
            if (VideoName(video) is not { } name || video.Bindings.ContainsKey("Source") || video.Attributes.ContainsKey("Source"))
                continue;
            foreach (var (handler, body) in Handlers(code))
            {
                if (!body.Contains("CurrentSelection", StringComparison.Ordinal) ||
                    !Regex.IsMatch(body, $@"\b{Regex.Escape(name)}\s*\.\s*Source\s*=[^;]*Resources\s*\["))
                    continue;
                var list = FindByAttribute(page.RootContent, "SelectionChanged", handler);
                var listElement = list is null ? null : doc.Descendants()
                    .FirstOrDefault(e => ((IXmlLineInfo)e).LineNumber == list.Line);
                if (list is null || listElement is null)
                    continue;
                var replaces = Regex.Matches(body, @"\.Replace\(\s*""(?<a>[^""]*)""\s*,\s*""(?<b>[^""]*)""\s*\)")
                    .Select(m => (m.Groups["a"].Value, m.Groups["b"].Value))
                    .ToList();
                var rows = listElement.Descendants()
                    .Where(e => e.Name.LocalName == "String")
                    .Select(e => e.Value.Trim())
                    .Where(v => v.Length > 0)
                    .Select(title =>
                    {
                        var key = replaces.Aggregate(title, (acc, r) => acc.Replace(r.Item1, r.Item2, StringComparison.Ordinal));
                        var url = catalog.TryResolveResource("{StaticResource " + key + "}", out var resolved) ? resolved : "";
                        return $"#{{ #value -> {MauiNaming.EscapeSmalltalkString(title)}. #videoSource -> {MauiNaming.EscapeSmalltalkString(url ?? "")} }}";
                    })
                    .ToList();
                if (rows.Count == 0)
                    continue;
                video.Attributes["ssVideoPickSource"] = "true";
                list.Attributes["ssVideoSelect"] = "source|videoSource";
                Seed(vm, "source", "''", page);
                Seed(vm, "items", "#( " + string.Join(" ", rows) + " )", page);
            }
        }
    }

    /// <summary>
    /// <c>Video BindingContext="{Binding Source={x:Reference collectionView}, Path=SelectedItem}" Source="{Binding VideoSource}"</c>:
    /// a row tap copies the row's VideoSource into the model key the Video reads.
    /// </summary>
    private static void HoistSelectedItemBinding(MauiPageInfo page, List<MauiXamlNode> videos)
    {
        foreach (var video in videos)
        {
            if (!video.Bindings.TryGetValue("Source", out var src) || string.IsNullOrWhiteSpace(src.Path) || src.Path == ".")
                continue;
            var context = video.Bindings.TryGetValue("BindingContext", out var ctxBind)
                ? ctxBind.RawExpression ?? ctxBind.Path
                : video.Attributes.GetValueOrDefault("BindingContext") ?? "";
            var refMatch = Regex.Match(context, @"x:Reference\s+(?<n>\w+)");
            if (!refMatch.Success || !context.Contains("SelectedItem", StringComparison.Ordinal))
                continue;
            var list = FindByAttribute(page.RootContent, "x:Name", refMatch.Groups["n"].Value)
                       ?? FindByAttribute(page.RootContent, "Name", refMatch.Groups["n"].Value);
            if (list is null)
                continue;
            var key = MauiNaming.ToCamelCase(src.Path);
            list.Attributes["ssVideoSelect"] = key + "|" + key;
            if (page.ViewModel is { } vm)
                Seed(vm, key, "''", page);
        }
    }

    /// <summary>
    /// <c>DataTrigger Binding="{Binding Source={x:Reference video}, Path=Source}"</c> reads the Video's own source key.
    /// </summary>
    private static void RemapSourceTriggers(MauiPageInfo page, List<MauiXamlNode> videos)
    {
        var bound = videos.Select(v => v.Bindings.TryGetValue("Source", out var b) ? b.Path : null)
            .FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && p != ".");
        if (bound is null)
            return;
        var key = MauiNaming.ToCamelCase(bound);
        void Walk(MauiXamlNode? node)
        {
            if (node is null) return;
            for (var i = 0; i < node.EnumDataTriggers.Count; i++)
            {
                var t = node.EnumDataTriggers[i];
                if (t.ModelKey == "source" && t.Member.Length == 0)
                    node.EnumDataTriggers[i] = t with { ModelKey = key };
            }
            foreach (var child in node.Children) Walk(child);
            Walk(node.ItemTemplate);
        }
        Walk(page.RootContent);
        Walk(page.DetailContent);
    }

    private static MauiXamlNode? FindByAttribute(MauiXamlNode? node, string attr, string value)
    {
        if (node is null) return null;
        if (node.Attributes.TryGetValue(attr, out var v) && v.Trim() == value)
            return node;
        foreach (var child in node.Children)
            if (FindByAttribute(child, attr, value) is { } found)
                return found;
        return null;
    }

    /// <summary>
    /// MAUI pages drive a named Video from code-behind (<c>video.Play()</c> / <c>Pause()</c> / <c>Stop()</c>) and
    /// bind <c>Status</c> / <c>Position</c> / <c>Duration</c> / <c>TimeToEnd</c> through <c>x:Reference</c>.
    /// Stamp the Video with the events it must report, the Buttons with their transport command, and a
    /// Slider subclass bound to Duration + Position as a seek bar; seed the model keys those use.
    /// </summary>
    private static void HoistTransport(MauiPageInfo page, List<MauiXamlNode> videos)
    {
        var xaml = !string.IsNullOrWhiteSpace(page.XamlFilePath) && File.Exists(page.XamlFilePath)
            ? File.ReadAllText(page.XamlFilePath)
            : "";
        var codeBehindPath = page.CodeBehindFilePath ?? (page.XamlFilePath + ".cs");
        var codeBehind = File.Exists(codeBehindPath) ? File.ReadAllText(codeBehindPath) : "";

        var commands = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var video in videos)
        {
            var name = VideoName(video);
            if (name is null) continue;
            foreach (var (handler, kind) in TransportHandlers(codeBehind, name))
                commands[handler] = kind;
        }

        var pickers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var video in videos)
        {
            var name = VideoName(video);
            if (name is null) continue;
            foreach (var (handler, kind) in PickHandlers(codeBehind, name))
                pickers[handler] = kind;
        }
        if (pickers.Count > 0)
        {
            foreach (var video in videos)
                if (!video.Bindings.ContainsKey("Source") && !video.Attributes.ContainsKey("Source"))
                    video.Attributes["ssVideoPickSource"] = "true";
            void StampPick(MauiXamlNode? node)
            {
                if (node is null) return;
                if (node.Attributes.TryGetValue("Clicked", out var clicked) &&
                    pickers.TryGetValue(clicked.Trim(), out var kind))
                    node.Attributes["ssPickMedia"] = kind;
                foreach (var child in node.Children) StampPick(child);
            }
            StampPick(page.RootContent);
            StampPick(page.DetailContent);
            if (page.ViewModel is { } pickVm)
                Seed(pickVm, "source", "''", page);
        }

        var status = commands.Count > 0 ||
                     Regex.IsMatch(xaml, @"\{Binding\s+(?:[^}]*Path=)?Status\b");
        var position = Regex.IsMatch(xaml, @"\{Binding\s+(?:[^}]*Path=)?(?:Position|TimeToEnd|Duration)\b");
        if (!status && !position)
            return;

        foreach (var video in videos)
        {
            if (status) video.Attributes["ssVideoStatus"] = "true";
            if (position) video.Attributes["ssVideoPosition"] = "true";
            if (commands.Count > 0) video.Attributes["ssVideoTransport"] = "true";
        }

        var hasSlider = false;
        void Stamp(MauiXamlNode? node)
        {
            if (node is null) return;
            if (node.Attributes.TryGetValue("Clicked", out var clicked) &&
                commands.TryGetValue(clicked.Trim(), out var kind))
                node.Attributes["ssVideoCommand"] = kind;
            if (node.Bindings.ContainsKey("Duration") && node.Bindings.ContainsKey("Position"))
            {
                node.Attributes["ssVideoPositionSlider"] = "true";
                hasSlider = true;
            }
            foreach (var child in node.Children) Stamp(child);
            Stamp(node.ItemTemplate);
        }
        Stamp(page.RootContent);
        Stamp(page.FlyoutContent);
        Stamp(page.DetailContent);

        if (page.ViewModel is not { } vm)
            return;
        if (status)
            Seed(vm, "status", "#notReady", page);
        if (commands.Count > 0)
            Seed(vm, "playState", "''", page);
        if (position || hasSlider)
        {
            Seed(vm, "positionSeconds", "0", page);
            Seed(vm, "durationSeconds", "0", page);
            Seed(vm, "position", "'00:00:00'", page);
            Seed(vm, "timeToEnd", "'00:00:00'", page);
        }
        if (hasSlider)
            Seed(vm, "seekTo", "-1", page);
    }

    private static void Seed(MauiViewModelInfo vm, string key, string value, MauiPageInfo page)
    {
        var prop = vm.Properties.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (prop is null)
        {
            vm.Properties.Add(new MauiStateProperty
            {
                ClrName = char.ToUpperInvariant(key[0]) + key[1..],
                Key = key,
                TypeName = value.StartsWith('\'') ? "string" : "object",
                TalkDSLDefault = value,
                SourceFile = page.XamlFilePath,
                Line = 0
            });
            return;
        }
        prop.TalkDSLDefault = value;
    }

    private static string? VideoName(MauiXamlNode video) =>
        video.Attributes.TryGetValue("x:Name", out var n) || video.Attributes.TryGetValue("Name", out n)
            ? n.Trim()
            : null;

    /// <summary>
    /// Code-behind handlers that await <c>MediaPicker.PickVideo(s)Async</c> / <c>PickPhoto(s)Async</c> and assign
    /// <c>{videoName}.Source = new FileVideoSource { File = … }</c>.
    /// </summary>
    public static IEnumerable<(string Handler, string Kind)> PickHandlers(string code, string videoName)
    {
        foreach (var (handler, body) in Handlers(code))
        {
            if (!Regex.IsMatch(body, @"MediaPicker\s*\.\s*Pick(?:Video|Photo)s?Async")) continue;
            if (!Regex.IsMatch(body, $@"\b{Regex.Escape(videoName)}\s*\.\s*Source\s*=")) continue;
            yield return (handler, Regex.IsMatch(body, @"PickPhotos?Async") ? "image" : "video");
        }
    }

    private static IEnumerable<(string Handler, string Body)> Handlers(string code)
    {
        foreach (Match m in Regex.Matches(code, @"void\s+(?<h>\w+)\s*\(\s*object[^)]*\)\s*\{"))
        {
            var start = m.Index + m.Length;
            var depth = 1;
            var i = start;
            for (; i < code.Length && depth > 0; i++)
            {
                if (code[i] == '{') depth++;
                else if (code[i] == '}') depth--;
            }
            yield return (m.Groups["h"].Value, code[start..Math.Min(i, code.Length)]);
        }
    }

    /// <summary>Code-behind handlers that call Play / Pause / Stop on <paramref name="videoName"/>.</summary>
    public static IEnumerable<(string Handler, string Kind)> TransportHandlers(string code, string videoName)
    {
        foreach (var (handler, body) in Handlers(code))
        {
            bool Calls(string verb) => Regex.IsMatch(body, $@"\b{Regex.Escape(videoName)}\s*\.\s*{verb}\s*\(\s*\)");
            var play = Calls("Play");
            var pause = Calls("Pause");
            var stop = Calls("Stop");
            var kind = play && pause ? "toggle" : stop ? "stop" : play ? "play" : pause ? "pause" : null;
            if (kind is not null)
                yield return (handler, kind);
        }
    }

    /// <summary>
    /// <c>x:Array</c> rows such as <c>VideoInfo VideoSource="{StaticResource Sintel}"</c> seed the model with
    /// resource markup; replace it with the App.xaml value so the row carries the real URL.
    /// </summary>
    public static void ResolveSeededResources(MauiViewModelInfo? vm, MauiStyleCatalog? catalog)
    {
        if (vm is null || catalog is null)
            return;
        foreach (var prop in vm.Properties)
        {
            if (!prop.TalkDSLDefault.Contains("{StaticResource", StringComparison.Ordinal))
                continue;
            prop.TalkDSLDefault = System.Text.RegularExpressions.Regex.Replace(
                prop.TalkDSLDefault,
                @"'\{StaticResource\s+(?<k>[A-Za-z_][A-Za-z0-9_]*)\}'",
                m => catalog.TryResolveResource("{StaticResource " + m.Groups["k"].Value + "}", out var v) &&
                     !string.IsNullOrWhiteSpace(v)
                    ? MauiNaming.EscapeSmalltalkString(v)
                    : m.Value);
        }
    }

    public static bool IsVideo(MauiXamlNode node) =>
        node.ElementName.Equals("Video", StringComparison.Ordinal) ||
        node.ElementName.EndsWith(":Video", StringComparison.Ordinal);

    private static void Collect(MauiXamlNode? node, List<MauiXamlNode> into)
    {
        if (node is null)
            return;
        if (IsVideo(node))
            into.Add(node);
        foreach (var child in node.Children)
            Collect(child, into);
        Collect(node.ItemTemplate, into);
        Collect(node.Header, into);
    }

    public static string? NestedSource(XDocument doc, int line)
    {
        var video = doc.Descendants()
            .FirstOrDefault(e => e.Name.LocalName == "Video" && ((IXmlLineInfo)e).LineNumber == line);
        var sourceProp = video?.Elements().FirstOrDefault(e => e.Name.LocalName == "Video.Source");
        var src = sourceProp?.Elements().FirstOrDefault();
        if (src is null)
            return null;

        var attrName = src.Name.LocalName switch
        {
            "UriVideoSource" => "Uri",
            "FileVideoSource" => "File",
            _ => "Path"
        };
        var direct = src.Attributes().FirstOrDefault(a => a.Name.LocalName == attrName)?.Value?.Trim();
        if (!string.IsNullOrWhiteSpace(direct))
            return direct;

        var prop = src.Elements().FirstOrDefault(e => e.Name.LocalName.EndsWith("." + attrName, StringComparison.Ordinal));
        var onPlatform = prop?.Elements().FirstOrDefault(e => e.Name.LocalName == "OnPlatform");
        if (onPlatform is null)
            return prop?.Value.Trim();

        string? Pick(string platform) => onPlatform.Elements()
            .Where(e => e.Name.LocalName == "On")
            .FirstOrDefault(e => (e.Attribute("Platform")?.Value ?? "")
                .Split(',', StringSplitOptions.TrimEntries)
                .Contains(platform, StringComparer.OrdinalIgnoreCase))
            ?.Attribute("Value")?.Value?.Trim();

        return Pick("MacCatalyst") ?? Pick("iOS")
               ?? onPlatform.Elements().FirstOrDefault(e => e.Name.LocalName == "On")?.Attribute("Value")?.Value?.Trim();
    }
}
