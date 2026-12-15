using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Compiles a MAUI Blazor Hybrid app's Razor components (<c>*.razor</c>), <c>wwwroot/</c>, and pure-.NET services
/// into a standalone Blazor WebAssembly static bundle under <c>{OutputDir}/Assets/blazor/</c>, so TalkDSL hosts
/// (Android <c>WebView</c>, iOS <c>WKWebView</c>, Live/Desktop) can execute real C# Blazor components offline
/// via <c>WebView new source: 'asset://blazor/index.html'</c>.
/// </summary>
public static class MauiBlazorWasmPublisher
{
    private static readonly Regex BlazorWebViewScriptRegex = new(
        @"<script\b[^>]*\bsrc\s*=\s*([""'])([^""']*blazor\.webview\.js)\1[^>]*>\s*</script>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ServiceRegRegex = new(
        @"builder\.Services\.(Add(?:Singleton|Scoped|Transient))\s*<\s*([A-Za-z_][A-Za-z0-9_.]*(?:\s*,\s*[A-Za-z_][A-Za-z0-9_.]*)?)\s*>\s*\(\s*\)",
        RegexOptions.Compiled);

    private static readonly Regex TypeDeclRegex = new(
        @"\b(?:class|record|struct|interface)\s+([A-Za-z_][A-Za-z0-9_]*)\b",
        RegexOptions.Compiled);

    private static readonly Regex NamespaceDeclRegex = new(
        @"\bnamespace\s+([A-Za-z_][A-Za-z0-9_.]*)",
        RegexOptions.Compiled);

    private static readonly string[] PlatformOnlyMarkers =
    [
        "Microsoft.Maui",
        "Xamarin.",
        "Android.",
        "UIKit",
        "AppKit",
        "Foundation",
        "Microsoft.UI.Xaml",
        "Windows.UI",
        "InitializeComponent(",
        "BindableObject",
        "ContentPage",
        "VisualElement",
        "IValueConverter",
        "IDrawable",
        ".Views."
    ];

    private static readonly Regex RazorUsingRegex = new(
        @"(?:@using|^\s*using)\s+([A-Za-z_][A-Za-z0-9_.]*)",
        RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex RazorInjectRegex = new(
        @"@inject\s+([A-Za-z_][A-Za-z0-9_.]*)\s+",
        RegexOptions.Compiled);

    /// <summary>
    /// Maps MAUI <c>BlazorWebView HostPage="wwwroot/index.html"</c> to TalkDSL's local asset scheme
    /// (<c>asset://blazor/index.html</c>).
    /// </summary>
    public static string ResolveHostPageSource(string? hostPage)
    {
        var path = (hostPage ?? "wwwroot/index.html").Trim().Replace('\\', '/').TrimStart('/');
        if (path.StartsWith("wwwroot/", StringComparison.OrdinalIgnoreCase))
            path = path["wwwroot/".Length..];
        if (string.IsNullOrWhiteSpace(path))
            path = "index.html";
        return $"asset://blazor/{path}";
    }

    /// <summary>
    /// Swaps MAUI Hybrid's <c>_framework/blazor.webview.js</c> (which requires native MAUI bridge interop)
    /// for standalone <c>_framework/blazor.webassembly.js</c>.
    /// </summary>
    public static string RewriteIndexHtmlForWasm(string html)
    {
        if (string.IsNullOrEmpty(html))
            return html;

        var rewritten = BlazorWebViewScriptRegex.Replace(
            html,
            "<script src=\"_framework/blazor.webassembly.js\"></script>");

        if (!rewritten.Contains("blazor.webassembly.js", StringComparison.OrdinalIgnoreCase))
        {
            const string scriptTag = "<script src=\"_framework/blazor.webassembly.js\"></script>";
            var bodyClose = rewritten.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            rewritten = bodyClose >= 0
                ? rewritten.Insert(bodyClose, $"    {scriptTag}\n")
                : rewritten + "\n" + scriptTag;
        }

        return rewritten;
    }

    /// <summary>
    /// Returns true if a C# source file contains only portable .NET types (no MAUI/Android/iOS/WinUI dependencies)
    /// so it can be compiled directly into the Blazor WebAssembly bundle.
    /// </summary>
    public static bool IsPureDotNetSource(string source)
    {
        if (string.IsNullOrWhiteSpace(source))
            return false;
        foreach (var marker in PlatformOnlyMarkers)
        {
            if (source.Contains(marker, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Extracts <c>builder.Services.AddSingleton&lt;T&gt;()</c> / Scoped / Transient registrations from
    /// <c>MauiProgram.cs</c> whose types exist in the portable C# sources.
    /// </summary>
    public static IReadOnlyList<string> ExtractPortableServiceRegistrations(
        string mauiProgramSource,
        IReadOnlySet<string> availableTypeNames)
    {
        var results = new List<string>();
        if (string.IsNullOrWhiteSpace(mauiProgramSource) || availableTypeNames.Count == 0)
            return results;

        foreach (Match m in ServiceRegRegex.Matches(mauiProgramSource))
        {
            var method = m.Groups[1].Value;
            var typeArgs = m.Groups[2].Value
                .Split(',')
                .Select(s => s.Trim())
                .Where(s => s.Length > 0)
                .ToList();
            if (typeArgs.Count == 0)
                continue;

            var allKnown = typeArgs.All(t =>
            {
                var leaf = t.Contains('.') ? t[(t.LastIndexOf('.') + 1)..] : t;
                return availableTypeNames.Contains(leaf);
            });
            if (!allKnown)
                continue;

            var line = $"builder.Services.{method}<{string.Join(", ", typeArgs)}>();";
            if (!results.Any(r => r.Equals(line, StringComparison.Ordinal)))
                results.Add(line);
        }

        return results;
    }

    /// <summary>
    /// Returns true when the MAUI project contains at least one <c>&lt;BlazorWebView&gt;</c> element.
    /// </summary>
    public static bool HasBlazorWebView(MauiProjectInfo project)
        => project.Pages.Any(p =>
            ContainsBlazorWebView(p.RootContent)
            || ContainsBlazorWebView(p.DetailContent)
            || ContainsBlazorWebView(p.FlyoutContent));

    /// <summary>
    /// Extracts the root component selector and type name from <c>&lt;BlazorWebView&gt;</c> XAML nodes.
    /// </summary>
    public static (string HostPage, string Selector, string ComponentType) ExtractBlazorHostInfo(
        MauiProjectInfo? project,
        string mauiRoot)
    {
        var hostPage = "wwwroot/index.html";
        var selector = "#app";
        var componentType = File.Exists(Path.Combine(mauiRoot, "Main.razor")) ? "Main" : "App";

        if (project is not null)
        {
            foreach (var page in project.Pages)
            {
                var bwv = FindFirstNode(page.RootContent, "BlazorWebView")
                    ?? FindFirstNode(page.DetailContent, "BlazorWebView")
                    ?? FindFirstNode(page.FlyoutContent, "BlazorWebView");
                if (bwv is null)
                    continue;

                if (bwv.Attributes.TryGetValue("HostPage", out var hp) && !string.IsNullOrWhiteSpace(hp))
                    hostPage = hp.Trim();

                var rc = FindFirstNode(bwv, "RootComponent");
                if (rc is not null)
                {
                    if (rc.Attributes.TryGetValue("Selector", out var sel) && !string.IsNullOrWhiteSpace(sel))
                        selector = sel.Trim();
                    if (rc.Attributes.TryGetValue("ComponentType", out var ct) && !string.IsNullOrWhiteSpace(ct))
                    {
                        var parsed = ParseXamlTypeName(ct);
                        if (!string.IsNullOrWhiteSpace(parsed))
                            componentType = parsed;
                    }
                }
                break;
            }
        }

        return (hostPage, selector, componentType);
    }

    /// <summary>
    /// Publishes a MAUI project's Blazor Hybrid content as standalone Blazor WebAssembly into
    /// <c>{outputDir}/Assets/blazor/</c>. Returns true when a WASM bundle was produced.
    /// </summary>
    public static bool TryPublishToAssets(
        string mauiProjectDir,
        string outputDir,
        MauiProjectInfo? project = null,
        List<MauiMigrationDiagnostic>? diagnostics = null)
    {
        var mauiRoot = ResolveCanonicalPath(mauiProjectDir);
        var outRoot = ResolveCanonicalPath(outputDir);
        if (!Directory.Exists(mauiRoot))
            return false;

        var (hostPage, selector, componentType) = ExtractBlazorHostInfo(project, mauiRoot);
        var hostPageFull = Path.Combine(mauiRoot, hostPage.Replace('/', Path.DirectorySeparatorChar));
        var razorFiles = EnumerateProjectFiles(mauiRoot, "*.razor").ToList();
        if (!File.Exists(hostPageFull) || razorFiles.Count == 0)
            return false;

        var (assemblyName, rootNamespace) = ReadCsprojNames(mauiRoot, project?.ProjectName ?? Path.GetFileName(mauiRoot));

        // Stage inside outputDir (canonical non-symlink path) so macOS /tmp → /private/tmp does not
        // confuse RazorSourceGenerator's folder-to-namespace computation.
        var stageDir = Path.Combine(outRoot, ".talkdsl-blazor-wasm-build");
        var publishDir = Path.Combine(stageDir, "_publish");
        try
        {
            if (Directory.Exists(stageDir))
                Directory.Delete(stageDir, recursive: true);
            Directory.CreateDirectory(stageDir);

            // 1. Copy wwwroot/** and rewrite HostPage index.html for Blazor WebAssembly.
            var wwwrootSrc = Path.Combine(mauiRoot, "wwwroot");
            var wwwrootDst = Path.Combine(stageDir, "wwwroot");
            if (Directory.Exists(wwwrootSrc))
            {
                CopyDirectory(wwwrootSrc, wwwrootDst, skipExtensions: null);
                var stagedHostPage = Path.Combine(stageDir, hostPage.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(stagedHostPage))
                {
                    var html = File.ReadAllText(stagedHostPage);
                    File.WriteAllText(stagedHostPage, RewriteIndexHtmlForWasm(html));
                }
            }

            // 2. Copy all *.razor, *.razor.cs, *.razor.css preserving relative folder structure,
            //    and collect namespaces / injected types referenced by the Razor components.
            var referencedNamespaces = new HashSet<string>(StringComparer.Ordinal);
            var referencedTypes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pattern in new[] { "*.razor", "*.razor.cs", "*.razor.css" })
            {
                foreach (var src in EnumerateProjectFiles(mauiRoot, pattern))
                {
                    var rel = Path.GetRelativePath(mauiRoot, src);
                    var dst = Path.Combine(stageDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                    File.Copy(src, dst, overwrite: true);

                    if (!pattern.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
                    {
                        var text = File.ReadAllText(src);
                        foreach (Match um in RazorUsingRegex.Matches(text))
                            referencedNamespaces.Add(um.Groups[1].Value);
                        foreach (Match im in RazorInjectRegex.Matches(text))
                        {
                            var tn = im.Groups[1].Value;
                            referencedTypes.Add(tn.Contains('.') ? tn[(tn.LastIndexOf('.') + 1)..] : tn);
                        }
                    }
                }
            }

            // 3. Copy pure-.NET C# files referenced by the Razor components (Data/*, Services/*, etc.)
            //    so unrelated MAUI ViewModels/Converters/Models cannot break the WASM compile.
            var candidateCs = new List<(string RelPath, string Code, HashSet<string> Namespaces, HashSet<string> Types)>();
            foreach (var src in EnumerateProjectFiles(mauiRoot, "*.cs"))
            {
                var fileName = Path.GetFileName(src);
                if (fileName.EndsWith(".xaml.cs", StringComparison.OrdinalIgnoreCase)
                    || fileName.EndsWith(".razor.cs", StringComparison.OrdinalIgnoreCase)
                    || fileName.Equals("MauiProgram.cs", StringComparison.OrdinalIgnoreCase)
                    || fileName.Equals("Program.cs", StringComparison.OrdinalIgnoreCase))
                    continue;

                var rel = Path.GetRelativePath(mauiRoot, src).Replace('\\', '/');
                if (rel.StartsWith("Platforms/", StringComparison.OrdinalIgnoreCase)
                    || rel.StartsWith("Properties/", StringComparison.OrdinalIgnoreCase)
                    || rel.StartsWith("Views/", StringComparison.OrdinalIgnoreCase))
                    continue;

                var code = File.ReadAllText(src);
                if (!IsPureDotNetSource(code))
                    continue;

                var fileNamespaces = new HashSet<string>(StringComparer.Ordinal);
                foreach (Match nm in NamespaceDeclRegex.Matches(code))
                    fileNamespaces.Add(nm.Groups[1].Value);
                var fileTypes = new HashSet<string>(StringComparer.Ordinal);
                foreach (Match tm in TypeDeclRegex.Matches(code))
                    fileTypes.Add(tm.Groups[1].Value);

                candidateCs.Add((rel, code, fileNamespaces, fileTypes));
            }

            // Fixed-point closure: include any portable .cs file whose namespace or type is referenced
            // by Razor components or by another already-included portable .cs file.
            var includedIndices = new HashSet<int>();
            bool added;
            do
            {
                added = false;
                for (var i = 0; i < candidateCs.Count; i++)
                {
                    if (includedIndices.Contains(i))
                        continue;
                    var item = candidateCs[i];
                    var needed = item.Namespaces.Any(ns => referencedNamespaces.Contains(ns) && !ns.Equals(rootNamespace, StringComparison.Ordinal))
                        || item.Types.Any(t => referencedTypes.Contains(t));
                    if (!needed)
                        continue;

                    includedIndices.Add(i);
                    added = true;
                    foreach (Match um in RazorUsingRegex.Matches(item.Code))
                        referencedNamespaces.Add(um.Groups[1].Value);
                }
            } while (added);

            var availableTypes = new HashSet<string>(StringComparer.Ordinal);
            var extraNamespaces = new HashSet<string>(StringComparer.Ordinal);
            foreach (var idx in includedIndices.OrderBy(i => i))
            {
                var item = candidateCs[idx];
                var dst = Path.Combine(stageDir, item.RelPath.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.WriteAllText(dst, item.Code);

                foreach (var t in item.Types)
                    availableTypes.Add(t);
                foreach (var ns in item.Namespaces)
                    extraNamespaces.Add(ns);
            }

            // 4. Discover portable DI service registrations from MauiProgram.cs.
            var mauiProgramPath = Path.Combine(mauiRoot, "MauiProgram.cs");
            var serviceLines = File.Exists(mauiProgramPath)
                ? ExtractPortableServiceRegistrations(File.ReadAllText(mauiProgramPath), availableTypes)
                : [];

            // 5. Generate Blazor WebAssembly csproj + Program.cs.
            var targetFramework = DetectBlazorTargetFramework();
            var wasmPackageVersion = targetFramework switch
            {
                "net11.0" => "11.0.0",
                "net10.0" => "10.0.0",
                "net9.0" => "9.0.0",
                _ => "10.0.0"
            };

            var csprojPath = Path.Combine(stageDir, $"{assemblyName}.csproj");
            File.WriteAllText(csprojPath, BuildWasmCsproj(targetFramework, assemblyName, rootNamespace, wasmPackageVersion));
            File.WriteAllText(
                Path.Combine(stageDir, "Program.cs"),
                BuildWasmProgramCs(rootNamespace, componentType, selector, extraNamespaces, serviceLines));

            // 6. Publish Blazor WebAssembly static bundle.
            var (exitCode, stdout, stderr) = RunDotnetPublish(csprojPath, publishDir);
            var publishedWwwroot = Path.Combine(publishDir, "wwwroot");
            if (exitCode != 0 || !Directory.Exists(publishedWwwroot))
            {
                diagnostics?.Add(new MauiMigrationDiagnostic(
                    MauiDiagnosticSeverity.Warning,
                    hostPage,
                    1,
                    "BlazorWebView",
                    $"Blazor WebAssembly publish exited with code {exitCode}: {TrimError(stderr, stdout)}",
                    "Ensure the .NET SDK and Microsoft.AspNetCore.Components.WebAssembly package are available, then re-run migrate-maui."));
                return false;
            }

            // 7. Copy static bundle into {outputDir}/Assets/blazor/ (omit .br/.gz/.map duplicates).
            var blazorAssetsDir = Path.Combine(outRoot, "Assets", "blazor");
            if (Directory.Exists(blazorAssetsDir))
                Directory.Delete(blazorAssetsDir, recursive: true);
            Directory.CreateDirectory(blazorAssetsDir);
            CopyDirectory(
                publishedWwwroot,
                blazorAssetsDir,
                skipExtensions: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".br", ".gz", ".map" });

            return File.Exists(Path.Combine(blazorAssetsDir, "index.html"))
                   || Directory.EnumerateFiles(blazorAssetsDir, "*.html", SearchOption.AllDirectories).Any();
        }
        finally
        {
            try
            {
                if (Directory.Exists(stageDir))
                    Directory.Delete(stageDir, recursive: true);
            }
            catch
            {
                // best-effort cleanup
            }
        }
    }

    private static string BuildWasmCsproj(
        string targetFramework,
        string assemblyName,
        string rootNamespace,
        string packageVersion) =>
        $"""
        <Project Sdk="Microsoft.NET.Sdk.BlazorWebAssembly">
          <PropertyGroup>
            <TargetFramework>{targetFramework}</TargetFramework>
            <AssemblyName>{assemblyName}</AssemblyName>
            <RootNamespace>{rootNamespace}</RootNamespace>
            <ImplicitUsings>enable</ImplicitUsings>
            <Nullable>disable</Nullable>
            <WasmFingerprintAssets>false</WasmFingerprintAssets>
            <BlazorEnableCompression>false</BlazorEnableCompression>
            <InvariantGlobalization>true</InvariantGlobalization>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="Microsoft.AspNetCore.Components.WebAssembly" Version="{packageVersion}" />
          </ItemGroup>
        </Project>
        """;

    private static string BuildWasmProgramCs(
        string rootNamespace,
        string componentType,
        string selector,
        IReadOnlySet<string> extraNamespaces,
        IReadOnlyList<string> serviceLines)
    {
        var sb = new StringBuilder();
        sb.AppendLine("using Microsoft.AspNetCore.Components.WebAssembly.Hosting;");
        sb.AppendLine($"using {rootNamespace};");
        foreach (var ns in extraNamespaces.OrderBy(x => x, StringComparer.Ordinal))
        {
            if (!ns.Equals(rootNamespace, StringComparison.Ordinal))
                sb.AppendLine($"using {ns};");
        }
        sb.AppendLine();
        sb.AppendLine("var builder = WebAssemblyHostBuilder.CreateDefault(args);");
        sb.AppendLine($"builder.RootComponents.Add<{componentType}>(\"{EscapeCSharp(selector)}\");");
        sb.AppendLine("builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });");
        foreach (var line in serviceLines)
            sb.AppendLine(line);
        sb.AppendLine("await builder.Build().RunAsync();");
        return sb.ToString();
    }

    private static string DetectBlazorTargetFramework()
    {
        var major = Environment.Version.Major;
        return major switch
        {
            >= 11 => "net11.0",
            10 => "net10.0",
            9 => "net9.0",
            _ => "net10.0"
        };
    }

    private static (string AssemblyName, string RootNamespace) ReadCsprojNames(string mauiRoot, string fallbackName)
    {
        var cleanFallback = Regex.Replace(fallbackName ?? "BlazorApp", @"[^A-Za-z0-9_]", "");
        if (cleanFallback.Length == 0)
            cleanFallback = "BlazorApp";

        var csproj = Directory.EnumerateFiles(mauiRoot, "*.csproj", SearchOption.TopDirectoryOnly).FirstOrDefault();
        if (csproj is null)
            return (cleanFallback, cleanFallback);

        var fileStem = Path.GetFileNameWithoutExtension(csproj);
        try
        {
            var doc = XDocument.Load(csproj);
            var asm = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "AssemblyName")?.Value.Trim();
            var ns = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "RootNamespace")?.Value.Trim();
            var assemblyName = string.IsNullOrWhiteSpace(asm) ? fileStem : asm;
            var rootNamespace = string.IsNullOrWhiteSpace(ns) ? assemblyName : ns;
            return (assemblyName, rootNamespace);
        }
        catch
        {
            return (fileStem, fileStem);
        }
    }

    private static (int ExitCode, string StdOut, string StdErr) RunDotnetPublish(string csprojPath, string publishDir)
    {
        var psi = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(csprojPath)!
        };
        psi.ArgumentList.Add("publish");
        psi.ArgumentList.Add(csprojPath);
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add("Release");
        psi.ArgumentList.Add("-o");
        psi.ArgumentList.Add(publishDir);

        using var proc = Process.Start(psi)!;
        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        var stderrTask = proc.StandardError.ReadToEndAsync();
        proc.WaitForExit();
        return (proc.ExitCode, stdoutTask.GetAwaiter().GetResult(), stderrTask.GetAwaiter().GetResult());
    }

    private static string ParseXamlTypeName(string raw)
    {
        var s = raw.Trim();
        var m = Regex.Match(s, @"x:Type\s+([^}\s]+)", RegexOptions.IgnoreCase);
        if (m.Success)
            s = m.Groups[1].Value;
        var colon = s.LastIndexOf(':');
        if (colon >= 0)
            s = s[(colon + 1)..];
        return s.Trim();
    }

    private static bool ContainsBlazorWebView(MauiXamlNode? node)
        => node is not null
           && (node.ElementName.Equals("BlazorWebView", StringComparison.Ordinal)
               || node.Children.Any(ContainsBlazorWebView));

    private static MauiXamlNode? FindFirstNode(MauiXamlNode? node, string elementName)
    {
        if (node is null)
            return null;
        if (node.ElementName.Equals(elementName, StringComparison.Ordinal))
            return node;
        foreach (var child in node.Children)
        {
            var found = FindFirstNode(child, elementName);
            if (found is not null)
                return found;
        }
        return null;
    }

    private static IEnumerable<string> EnumerateProjectFiles(string root, string searchPattern)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            foreach (var file in Directory.EnumerateFiles(dir, searchPattern, SearchOption.TopDirectoryOnly))
                yield return file;

            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                var name = Path.GetFileName(sub);
                if (name.Equals("bin", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("obj", StringComparison.OrdinalIgnoreCase)
                    || name.Equals(".git", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith(".", StringComparison.Ordinal)
                    || name.EndsWith("-TalkDSL", StringComparison.OrdinalIgnoreCase))
                    continue;
                stack.Push(sub);
            }
        }
    }

    private static void CopyDirectory(string sourceDir, string destDir, IReadOnlySet<string>? skipExtensions)
    {
        Directory.CreateDirectory(destDir);
        foreach (var file in Directory.EnumerateFiles(sourceDir))
        {
            var ext = Path.GetExtension(file);
            if (skipExtensions is not null && skipExtensions.Contains(ext))
                continue;
            File.Copy(file, Path.Combine(destDir, Path.GetFileName(file)), overwrite: true);
        }
        foreach (var sub in Directory.EnumerateDirectories(sourceDir))
        {
            CopyDirectory(sub, Path.Combine(destDir, Path.GetFileName(sub)), skipExtensions);
        }
    }

    private static string ResolveCanonicalPath(string path)
    {
        var full = Path.GetFullPath(path);
        // Resolve macOS /tmp → /private/tmp symlink when the directory already exists.
        if (OperatingSystem.IsMacOS() && full.StartsWith("/tmp/", StringComparison.Ordinal))
            return "/private" + full;
        if (OperatingSystem.IsMacOS() && full == "/tmp")
            return "/private/tmp";
        return full;
    }

    private static string EscapeCSharp(string value)
        => value.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string TrimError(string stderr, string stdout)
    {
        var text = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
        text = text.Trim();
        return text.Length > 400 ? text[..400] + "…" : text;
    }
}
