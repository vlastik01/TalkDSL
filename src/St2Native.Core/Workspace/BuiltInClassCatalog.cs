using St2Native.Core.Ast;

namespace St2Native.Core.Workspace;

public sealed record BuiltInClassSpec(
    string Name,
    string? SuperclassName,
    string PackageName,
    string InstanceVariableNames,
    string Comment,
    bool IsWidget,
    IReadOnlyList<MethodNode> Methods)
{
    public string GetDefinitionSource()
    {
        var superName = string.IsNullOrWhiteSpace(SuperclassName) ? "nil" : SuperclassName;
        return
            $"\"{Comment}\"\n" +
            $"{superName} subclass: #{Name}\n" +
            $"    instanceVariableNames: '{InstanceVariableNames}'\n" +
            "    classVariableNames: ''.";
    }
}

public static class BuiltInClassCatalog
{
    public const string KernelPackage = "SmallSharp-Kernel";
    public const string UiPackage = "SmallSharp-UI";

    public static IReadOnlyList<BuiltInClassSpec> All { get; } = BuildCatalog();

    private static readonly Dictionary<string, BuiltInClassSpec> ByName =
        All.ToDictionary(c => c.Name, StringComparer.Ordinal);

    private static readonly HashSet<string> WidgetClassNames =
        All.Where(c => c.IsWidget).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);

    public static IReadOnlyList<string> BuiltInPackages { get; } = new[]
    {
        UiPackage,
        KernelPackage
    };

    public static bool TryGet(string name, out BuiltInClassSpec spec)
        => ByName.TryGetValue(name, out spec!);

    public static bool IsBuiltIn(string name) => ByName.ContainsKey(name);

    public static bool IsBuiltInPackage(string? packageName)
        => packageName is UiPackage or KernelPackage;

    public static bool IsWidgetClass(string name) => WidgetClassNames.Contains(name);

    public static string? GetSuperclassName(string name)
        => ByName.TryGetValue(name, out var spec) ? spec.SuperclassName : null;

    public static IReadOnlyList<BuiltInClassSpec> GetPackageClasses(string packageName)
        => All.Where(c => c.PackageName == packageName).ToList();

    private static IReadOnlyList<BuiltInClassSpec> BuildCatalog() => new List<BuiltInClassSpec>
    {
        // --- SmallSharp-Kernel ---
        new(
            Name: "SmalltalkObject",
            SuperclassName: null,
            PackageName: KernelPackage,
            InstanceVariableNames: "",
            Comment: "Built-in root class of the SmallSharp object hierarchy.",
            IsWidget: false,
            Methods: new[]
            {
                M("SmalltalkObject", "new", "instance-creation", isClassSide: true,
                    "\"Create and return a new instance of the receiver.\"\n    <primitive: #instantiate>\n    ^ self"),
                M("SmalltalkObject", "yourself", "accessing", false,
                    "\"Return the receiver (commonly used to finish a message cascade).\"\n    ^ self"),
                M("SmalltalkObject", "asString", "converting", false,
                    "\"Return a printable string representation of the receiver.\"\n    <primitive: #asString>\n    ^ self"),
                M("SmalltalkObject", "match:", "pattern-matching", false,
                    "\"Match the receiver against a dictionary of case blocks (must include #_ wildcard).\"\n    <primitive: #match>\n    ^ self",
                    "caseDict"),
                M("SmalltalkObject", "halt", "debugging", false,
                    "\"Pause execution in the SmallSharp Debugger at this statement.\"\n    <primitive: #halt>\n    ^ self"),
                M("SmalltalkObject", "haltIf:", "debugging", false,
                    "\"Pause execution in the SmallSharp Debugger when condition is true.\"\n    <primitive: #haltIf>\n    ^ self",
                    "condition"),
                M("SmalltalkObject", "inspect", "debugging", false,
                    "\"Write a formatted inspection of the receiver to the Transcript.\"\n    <primitive: #inspect>\n    ^ self")
            }),

        new(
            Name: "SmalltalkMVUApp",
            SuperclassName: "SmalltalkObject",
            PackageName: KernelPackage,
            InstanceVariableNames: "",
            Comment: "Built-in Model-View-Update (MVU) application base class. Subclass and override init, update:model:, and view:dispatch:.",
            IsWidget: false,
            Methods: new[]
            {
                M("SmalltalkMVUApp", "init", "mvu-lifecycle", false,
                    "\"Return the initial immutable model dictionary.\"\n    ^ #{ }"),
                M("SmalltalkMVUApp", "update:model:", "mvu-lifecycle", false,
                    "\"Return the next immutable model state for msg and model.\"\n    ^ model",
                    "msg", "model"),
                M("SmalltalkMVUApp", "view:dispatch:", "ui-views", false,
                    "\"Return the declarative View tree for model; call dispatch value: #msg on user actions.\"\n    ^ VerticalStack new yourself",
                    "model", "dispatch")
            }),

        new(
            Name: "SmallSharpProject",
            SuperclassName: "SmalltalkObject",
            PackageName: KernelPackage,
            InstanceVariableNames: "",
            Comment: "Built-in declarative project extraction manifest base class.",
            IsWidget: false,
            Methods: new[]
            {
                M("SmallSharpProject", "spec", "project-spec", isClassSide: true,
                    "\"Return a dictionary describing #name, #entryClass, #packages, and #targets.\"\n    ^ #{ }")
            }),

        // --- SmallSharp-UI: Abstract View & Layout Hierarchy ---
        new(
            Name: "View",
            SuperclassName: "SmalltalkObject",
            PackageName: UiPackage,
            InstanceVariableNames: "padding backgroundColor foregroundColor width height cornerRadius opacity",
            Comment: "Abstract base class for all declarative SmallSharp UI views and layouts.",
            IsWidget: false,
            Methods: new[]
            {
                M("View", "new", "instance-creation", isClassSide: true,
                    "\"Construct a new declarative widget node of this View class.\"\n    <primitive: #widgetNew>\n    ^ self"),
                M("View", "padding:", "styling", false,
                    "\"Set inner padding in logical pixels and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("View", "backgroundColor:", "styling", false,
                    "\"Set the background color symbol or hex string and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("View", "foregroundColor:", "styling", false,
                    "\"Set the foreground/text color and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("View", "width:", "sizing", false,
                    "\"Set preferred width in logical pixels and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("View", "height:", "sizing", false,
                    "\"Set preferred height in logical pixels and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("View", "cornerRadius:", "styling", false,
                    "\"Set corner rounding radius in logical pixels and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "radius"),
                M("View", "opacity:", "styling", false,
                    "\"Set view opacity between 0.0 and 1.0 and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alpha")
            }),

        new(
            Name: "Layout",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "spacing alignment children",
            Comment: "Abstract container View that arranges child View nodes.",
            IsWidget: false,
            Methods: new[]
            {
                M("Layout", "add:", "children", false,
                    "\"Append a child View node to this layout container and return the receiver.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView"),
                M("Layout", "spacing:", "layout", false,
                    "\"Set spacing between arranged child views in logical pixels.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("Layout", "alignment:", "layout", false,
                    "\"Set cross-axis alignment (#start, #center, #end, #stretch).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol")
            }),

        // --- SmallSharp-UI: Concrete Layouts ---
        new(
            Name: "VerticalStack",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "",
            Comment: "Arranges child views vertically from top to bottom (SwiftUI VStack / Compose Column / Avalonia vertical StackPanel).",
            IsWidget: true,
            Methods: new[]
            {
                M("VerticalStack", "spacing:", "layout", false,
                    "\"Set vertical gap between stacked child views.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("VerticalStack", "add:", "children", false,
                    "\"Append a child view below previous children.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView"),
                M("VerticalStack", "alignment:", "layout", false,
                    "\"Set horizontal alignment of children (#leading, #center, #trailing, #stretch).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol")
            }),

        new(
            Name: "HorizontalStack",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "",
            Comment: "Arranges child views horizontally side-by-side (SwiftUI HStack / Compose Row / Avalonia horizontal StackPanel).",
            IsWidget: true,
            Methods: new[]
            {
                M("HorizontalStack", "spacing:", "layout", false,
                    "\"Set horizontal gap between child views.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("HorizontalStack", "add:", "children", false,
                    "\"Append a child view to the right of previous children.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView"),
                M("HorizontalStack", "alignment:", "layout", false,
                    "\"Set vertical alignment of children (#top, #center, #bottom, #stretch).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol")
            }),

        new(
            Name: "ResponsiveStack",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "breakpoint",
            Comment: "Adaptive layout that switches between HorizontalStack and VerticalStack based on Screen sizeClass.",
            IsWidget: true,
            Methods: new[]
            {
                M("ResponsiveStack", "spacing:", "layout", false,
                    "\"Set gap between child views along the active axis.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("ResponsiveStack", "breakpoint:", "layout", false,
                    "\"Set width threshold in logical pixels for switching from vertical to horizontal.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("ResponsiveStack", "add:", "children", false,
                    "\"Append a child view to the responsive container.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView")
            }),

        new(
            Name: "Card",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "elevation",
            Comment: "Framed container surface with padding, rounded corners, and optional elevation.",
            IsWidget: true,
            Methods: new[]
            {
                M("Card", "add:", "children", false,
                    "\"Add content view inside the card container.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView"),
                M("Card", "elevation:", "styling", false,
                    "\"Set visual drop-shadow elevation depth.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "depth")
            }),

        new(
            Name: "ScrollView",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "orientation",
            Comment: "Scrollable viewport container for content larger than its bounds.",
            IsWidget: true,
            Methods: new[]
            {
                M("ScrollView", "add:", "children", false,
                    "\"Add child content inside the scrollable viewport.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView"),
                M("ScrollView", "orientation:", "layout", false,
                    "\"Set scroll direction (#vertical or #horizontal).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "axisSymbol")
            }),

        // --- SmallSharp-UI: Leaf & Data Views ---
        new(
            Name: "ListView",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "items spacing",
            Comment: "Renders a vertical list of item values or row views.",
            IsWidget: true,
            Methods: new[]
            {
                M("ListView", "items:", "data", false,
                    "\"Bind an immutable collection of items to display.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "collection"),
                M("ListView", "spacing:", "layout", false,
                    "\"Set vertical spacing between rendered rows.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels")
            }),

        new(
            Name: "Label",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "text fontSize bold italic color",
            Comment: "Displays static or model-bound text (SwiftUI Text / Compose Text / Avalonia TextBlock).",
            IsWidget: true,
            Methods: new[]
            {
                M("Label", "text:", "content", false,
                    "\"Set the displayed text string.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aString"),
                M("Label", "fontSize:", "typography", false,
                    "\"Set text font size in points.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "points"),
                M("Label", "bold", "typography", false,
                    "\"Render label text in bold font weight.\"\n    <primitive: #widgetFlag>\n    ^ self"),
                M("Label", "italic", "typography", false,
                    "\"Render label text in italic style.\"\n    <primitive: #widgetFlag>\n    ^ self"),
                M("Label", "color:", "styling", false,
                    "\"Set text color symbol or hex string.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "colorValue")
            }),

        new(
            Name: "Button",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "text onTap",
            Comment: "Interactive button that invokes an MVU dispatch block on tap/click.",
            IsWidget: true,
            Methods: new[]
            {
                M("Button", "text:", "content", false,
                    "\"Set the button caption text.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aString"),
                M("Button", "onTap:", "events", false,
                    "\"Attach a zero-argument block invoked when clicked (e.g. [ dispatch value: #increment ]).\"\n    <primitive: #widgetOnTap>\n    ^ self",
                    "actionBlock")
            }),

        new(
            Name: "TextField",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "text placeholder onChange",
            Comment: "Single-line editable text input view.",
            IsWidget: true,
            Methods: new[]
            {
                M("TextField", "text:", "content", false,
                    "\"Set the current text value.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aString"),
                M("TextField", "placeholder:", "content", false,
                    "\"Set hint text shown when empty.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "hintString"),
                M("TextField", "onChange:", "events", false,
                    "\"Attach a one-argument block called when the text changes.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "changeBlock")
            }),

        new(
            Name: "Image",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "source aspectFit",
            Comment: "Displays a local asset or remote image.",
            IsWidget: true,
            Methods: new[]
            {
                M("Image", "source:", "content", false,
                    "\"Set asset name or URI of the image.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "assetOrUrl"),
                M("Image", "aspectFit", "layout", false,
                    "\"Scale the image uniformly to fit within its bounds.\"\n    <primitive: #widgetFlag>\n    ^ self")
            }),

        new(
            Name: "Spacer",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "minLength",
            Comment: "Flexible empty space that expands along a Layout axis.",
            IsWidget: true,
            Methods: new[]
            {
                M("Spacer", "minLength:", "sizing", false,
                    "\"Set minimum spacer length in logical pixels.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels")
            })
    };

    private static MethodNode M(
        string className,
        string selector,
        string protocol,
        bool isClassSide,
        string body,
        params string[] parameters)
    {
        var side = isClassSide ? " class" : string.Empty;
        string header;
        if (parameters.Length == 0)
        {
            header = selector;
        }
        else
        {
            var parts = selector.Split(':', StringSplitOptions.RemoveEmptyEntries);
            var pairs = new List<string>(parameters.Length);
            for (int i = 0; i < parts.Length && i < parameters.Length; i++)
                pairs.Add($"{parts[i]}: {parameters[i]}");
            header = string.Join(" ", pairs);
        }

        var rawSource =
            $"{className}{side} >> {header} [\n" +
            $"    <protocol: '{protocol}'>\n" +
            $"    {body}\n" +
            "]";

        return new MethodNode
        {
            ClassName = className,
            Selector = selector,
            Protocol = protocol,
            IsClassSide = isClassSide,
            Parameters = parameters.ToList(),
            BodySource = body,
            RawSource = rawSource,
            FilePath = "<built-in>",
            StartLine = 1
        };
    }
}
