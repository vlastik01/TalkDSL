using System.Xml.Linq;

namespace St2Native.Core.Migration.Xamarin;

/// <summary>Finds the Xamarin.Forms shared project and its Android / iOS heads in a solution folder.</summary>
public static class XamarinProjectScanner
{
    private static readonly string[] IgnoredDirectories = ["bin", "obj", ".git", ".vs", "packages", "node_modules"];

    public static IReadOnlyList<XamarinProjectInfo> Scan(string solutionDir)
    {
        var projects = new List<XamarinProjectInfo>();
        foreach (var csproj in EnumerateFiles(solutionDir, "*.csproj"))
        {
            var text = File.ReadAllText(csproj);
            var packages = ReadPackages(csproj, text);
            var kind = Classify(text, packages);
            var dir = Path.GetDirectoryName(csproj)!;
            var name = Path.GetFileNameWithoutExtension(csproj);
            projects.Add(new XamarinProjectInfo(kind, name, csproj, dir, packages)
            {
                ProjectReferences = ReadProjectReferences(dir, text),
                IsTest = IsTestProject(name, packages),
                IsAppExtension = Contains(text, IosAppExtensionProjectType),
                StartsFormsApp = kind is XamarinProjectKind.Android or XamarinProjectKind.iOS
                    && EnumerateFiles(dir, "*.cs").Any(f => File.ReadAllText(f).Contains("LoadApplication(", StringComparison.Ordinal)),
                IsSdkStyle = Contains(text, "<Project Sdk="),
            });
        }

        return projects;
    }

    private const string IosAppExtensionProjectType = "EE2C853D-36AF-4FDB-B1AD-8E90477E2198";

    private static readonly string[] TestPackagePrefixes =
        ["xunit", "NUnit", "MSTest.", "Microsoft.NET.Test.Sdk", "Xamarin.UITest"];

    private static bool IsTestProject(string name, IReadOnlyList<XamarinPackageReference> packages) =>
        packages.Any(p => TestPackagePrefixes.Any(t => p.Id.StartsWith(t, StringComparison.OrdinalIgnoreCase)))
        || name.EndsWith("Tests", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith(".Test", StringComparison.OrdinalIgnoreCase)
        || name.Contains("TestRunner", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<string> ReadProjectReferences(string dir, string text)
    {
        try
        {
            return XDocument.Parse(text).Descendants()
                .Where(e => e.Name.LocalName == "ProjectReference")
                .Select(e => (string?)e.Attribute("Include"))
                .Where(i => !string.IsNullOrWhiteSpace(i))
                .Select(i => Path.GetFullPath(Path.Combine(dir, i!.Replace('\\', Path.DirectorySeparatorChar))))
                .ToList();
        }
        catch (System.Xml.XmlException)
        {
            return [];
        }
    }

    public static IEnumerable<string> EnumerateFiles(string root, string pattern)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        var found = new List<string>();
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            foreach (var file in Directory.EnumerateFiles(dir, pattern))
                found.Add(file);
            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                var name = Path.GetFileName(sub);
                if (!IgnoredDirectories.Contains(name, StringComparer.OrdinalIgnoreCase))
                    stack.Push(sub);
            }
        }

        found.Sort(StringComparer.Ordinal);
        return found;
    }

    private static XamarinProjectKind Classify(string text, IReadOnlyList<XamarinPackageReference> packages)
    {
        if (Contains(text, "MonoAndroid") || Contains(text, "Xamarin.Android.CSharp.targets")
            || Contains(text, "<AndroidApplication>true") || Contains(text, "-android</TargetFramework"))
            return XamarinProjectKind.Android;
        if (Contains(text, "Xamarin.iOS") || Contains(text, "-ios</TargetFramework"))
            return XamarinProjectKind.iOS;
        if (packages.Any(p => p.Id.Equals("Xamarin.Forms", StringComparison.OrdinalIgnoreCase)))
            return XamarinProjectKind.Shared;
        return XamarinProjectKind.Other;
    }

    private static bool Contains(string text, string token) => text.Contains(token, StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<XamarinPackageReference> ReadPackages(string csproj, string text)
    {
        var result = new List<XamarinPackageReference>();
        try
        {
            var doc = XDocument.Parse(text);
            foreach (var pr in doc.Descendants().Where(e => e.Name.LocalName == "PackageReference"))
            {
                var id = (string?)pr.Attribute("Include");
                if (string.IsNullOrWhiteSpace(id))
                    continue;
                var version = (string?)pr.Attribute("Version")
                    ?? pr.Elements().FirstOrDefault(e => e.Name.LocalName == "Version")?.Value;
                result.Add(new XamarinPackageReference(id, version));
            }
        }
        catch (System.Xml.XmlException)
        {
            // Malformed project files are reported by the migrator as unparsed.
        }

        var packagesConfig = Path.Combine(Path.GetDirectoryName(csproj)!, "packages.config");
        if (File.Exists(packagesConfig))
        {
            try
            {
                foreach (var p in XDocument.Load(packagesConfig).Descendants("package"))
                {
                    var id = (string?)p.Attribute("id");
                    if (!string.IsNullOrWhiteSpace(id) && result.All(r => !r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
                        result.Add(new XamarinPackageReference(id, (string?)p.Attribute("version")));
                }
            }
            catch (System.Xml.XmlException)
            {
            }
        }

        return result;
    }
}
