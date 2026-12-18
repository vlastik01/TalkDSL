using System.Text.Json;
using System.Text.Json.Serialization;

namespace St2Native.Core.AppIr;

/// <summary>
/// Architecture-neutral application document (<c>*.appir.json</c>). The app section (state, actions,
/// views, view-model groupings) is the editable semantic model; <see cref="Files"/> keeps everything
/// else verbatim so `.st` → AppIr → `.st` is lossless.
/// </summary>
public sealed class AppIrDocument
{
    public const string CurrentSchema = "talkdsl.appir/1";

    /// <summary>Path or URL of <c>appir.schema.json</c>, for editor validation and completion.</summary>
    [JsonPropertyName("$schema")]
    public string? JsonSchema { get; set; }
    public string Schema { get; set; } = CurrentSchema;
    public string Name { get; set; } = string.Empty;
    /// <summary><c>mvu</c> or <c>mvvm</c>: the pattern of the source the document was ingested from.</summary>
    public string Pattern { get; set; } = "mvu";
    public AppIrOrigin? Origin { get; set; }
    public AppIrApp? App { get; set; }
    public List<AppIrFile> Files { get; set; } = new();
}

public sealed class AppIrOrigin
{
    /// <summary><c>talkdsl</c>, <c>maui</c>, <c>xamarin</c> or <c>manual</c>.</summary>
    public string Kind { get; set; } = "talkdsl";
    public string? Path { get; set; }
}

public sealed class AppIrApp
{
    public string ClassName { get; set; } = string.Empty;
    public string Superclass { get; set; } = "SmalltalkMVUApp";
    public List<AppIrField> State { get; set; } = new();
    public AppIrUpdate? Update { get; set; }
    public List<AppIrView> Views { get; set; } = new();
    /// <summary>MVVM grouping overlay: which fields and actions belong to which view model.</summary>
    public List<AppIrViewModel> ViewModels { get; set; } = new();
}

public sealed class AppIrField
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Canonical AppIr type (<c>String</c>, <c>List&lt;String&gt;</c>, …) or null when unknown.</summary>
    public string? Type { get; set; }
    public AppIrExpr Initial { get; set; } = new AppIrLiteralExpr();
}

public sealed class AppIrUpdate
{
    public string MessageParameter { get; set; } = "msg";
    public string ModelParameter { get; set; } = "model";
    public List<AppIrAction> Actions { get; set; } = new();
    /// <summary>Body for unknown messages; usually <c>model</c> (no change).</summary>
    public AppIrOpBlock? Default { get; set; }
}

public sealed class AppIrAction
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Optional guard; metadata for MVVM <c>CanExecute</c>/disabled buttons. Not printed into update.</summary>
    public AppIrExpr? EnabledWhen { get; set; }
    public AppIrOpBlock Body { get; set; } = new();
}

/// <summary>
/// Ordered state transformations. <c>chain</c> style reads fields from the state before the action
/// (<c>(model at: #a putImmutable: x) at: #b putImmutable: y</c>); <c>sequence</c> style threads a
/// temporary so <see cref="AppIrFieldExpr"/> reads with <c>At = "current"</c> see earlier ops.
/// </summary>
public sealed class AppIrOpBlock
{
    /// <summary><c>chain</c>, <c>sequence</c> or <c>raw</c> (TalkDSL block kept in <see cref="Code"/>).</summary>
    public string Style { get; set; } = "chain";
    public string? Temp { get; set; }
    public List<AppIrOp> Ops { get; set; } = new();
    public string? Code { get; set; }
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "op")]
[JsonDerivedType(typeof(AppIrSetOp), "set")]
[JsonDerivedType(typeof(AppIrToggleOp), "toggle")]
[JsonDerivedType(typeof(AppIrAddOp), "add")]
[JsonDerivedType(typeof(AppIrRemoveAtOp), "removeAt")]
[JsonDerivedType(typeof(AppIrWhenOp), "when")]
[JsonDerivedType(typeof(AppIrEffectOp), "effect")]
[JsonDerivedType(typeof(AppIrRawOp), "raw")]
public abstract class AppIrOp;

public sealed class AppIrSetOp : AppIrOp
{
    public string Field { get; set; } = string.Empty;
    public AppIrExpr Value { get; set; } = new AppIrLiteralExpr();
}

public sealed class AppIrToggleOp : AppIrOp
{
    public string Field { get; set; } = string.Empty;
}

/// <summary>Append <see cref="Value"/> to the list field.</summary>
public sealed class AppIrAddOp : AppIrOp
{
    public string Field { get; set; } = string.Empty;
    public AppIrExpr Value { get; set; } = new AppIrLiteralExpr();
}

/// <summary>Remove the element at the 1-based <see cref="Index"/> of the list field.</summary>
public sealed class AppIrRemoveAtOp : AppIrOp
{
    public string Field { get; set; } = string.Empty;
    public AppIrExpr Index { get; set; } = new AppIrLiteralExpr();
}

/// <summary>Conditional; only valid as the first op of a chain block.</summary>
public sealed class AppIrWhenOp : AppIrOp
{
    public AppIrExpr Condition { get; set; } = new AppIrLiteralExpr();
    public AppIrOpBlock Then { get; set; } = new();
    public AppIrOpBlock Else { get; set; } = new();
}

/// <summary>Side effect (command) attached to the new state, e.g. an HTTP request.</summary>
public sealed class AppIrEffectOp : AppIrOp
{
    public AppIrExpr Command { get; set; } = new AppIrLiteralExpr();
    /// <summary>Qualified names of the <see cref="AppIrPrimitiveContract"/>s the command calls (derived; not printed).</summary>
    public List<string>? Primitives { get; set; }
}

/// <summary>Statement kept as TalkDSL code (sequence style only).</summary>
public sealed class AppIrRawOp : AppIrOp
{
    public string Code { get; set; } = string.Empty;
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(AppIrLiteralExpr), "literal")]
[JsonDerivedType(typeof(AppIrListExpr), "list")]
[JsonDerivedType(typeof(AppIrRecordExpr), "record")]
[JsonDerivedType(typeof(AppIrFieldExpr), "field")]
[JsonDerivedType(typeof(AppIrPayloadExpr), "payload")]
[JsonDerivedType(typeof(AppIrVarExpr), "var")]
[JsonDerivedType(typeof(AppIrUnaryExpr), "unary")]
[JsonDerivedType(typeof(AppIrBinaryExpr), "binary")]
[JsonDerivedType(typeof(AppIrIfExpr), "if")]
[JsonDerivedType(typeof(AppIrWidgetExpr), "widget")]
[JsonDerivedType(typeof(AppIrDispatchExpr), "dispatch")]
[JsonDerivedType(typeof(AppIrViewRefExpr), "viewRef")]
[JsonDerivedType(typeof(AppIrMatchExpr), "match")]
[JsonDerivedType(typeof(AppIrRawExpr), "raw")]
public abstract class AppIrExpr;

public sealed class AppIrLiteralExpr : AppIrExpr
{
    /// <summary><c>string</c>, <c>symbol</c>, <c>int</c>, <c>float</c>, <c>char</c>, <c>bool</c> or <c>nil</c>.</summary>
    public string Type { get; set; } = "nil";
    /// <summary>Exact source text of numbers, the content of strings/symbols/chars, <c>true</c>/<c>false</c> for bools.</summary>
    public string? Value { get; set; }
}

public sealed class AppIrListExpr : AppIrExpr
{
    public List<AppIrExpr> Items { get; set; } = new();
}

public sealed class AppIrRecordExpr : AppIrExpr
{
    public List<AppIrNamedExpr> Fields { get; set; } = new();
}

public sealed class AppIrNamedExpr
{
    public string Name { get; set; } = string.Empty;
    public AppIrExpr Value { get; set; } = new AppIrLiteralExpr();
}

public sealed class AppIrFieldExpr : AppIrExpr
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Null/<c>before</c>: state before the action; <c>current</c>: the running state of a sequence block.</summary>
    public string? At { get; set; }
}

/// <summary>Message payload: <c>msg at: #key</c>, or the message itself when <see cref="Key"/> is null.</summary>
public sealed class AppIrPayloadExpr : AppIrExpr
{
    public string? Key { get; set; }
}

/// <summary>A local name: event argument, block parameter, <c>model</c>/<c>dispatch</c> in views.</summary>
public sealed class AppIrVarExpr : AppIrExpr
{
    public string Name { get; set; } = string.Empty;
}

public sealed class AppIrUnaryExpr : AppIrExpr
{
    public string Op { get; set; } = string.Empty;
    public AppIrExpr Operand { get; set; } = new AppIrLiteralExpr();
}

public sealed class AppIrBinaryExpr : AppIrExpr
{
    public string Op { get; set; } = string.Empty;
    public AppIrExpr Left { get; set; } = new AppIrLiteralExpr();
    public AppIrExpr Right { get; set; } = new AppIrLiteralExpr();
}

public sealed class AppIrIfExpr : AppIrExpr
{
    public AppIrExpr Condition { get; set; } = new AppIrLiteralExpr();
    public AppIrExpr? Then { get; set; }
    public AppIrExpr? Else { get; set; }
    /// <summary>True when the else branch comes first (<c>ifFalse:ifTrue:</c>).</summary>
    public bool ElseFirst { get; set; }
}

public sealed class AppIrWidgetExpr : AppIrExpr
{
    public string Widget { get; set; } = string.Empty;
    /// <summary>Ordered members: properties, flags and children in source order.</summary>
    public List<AppIrWidgetMember> Members { get; set; } = new();
}

/// <summary>Exactly one of <see cref="Prop"/> (+ <see cref="Value"/>), <see cref="Flag"/> or <see cref="Child"/>.</summary>
public sealed class AppIrWidgetMember
{
    public string? Prop { get; set; }
    public AppIrExpr? Value { get; set; }
    public string? Flag { get; set; }
    public AppIrExpr? Child { get; set; }
}

/// <summary>Event handler that dispatches an action, optionally with a payload built from <see cref="Param"/>.</summary>
public sealed class AppIrDispatchExpr : AppIrExpr
{
    public string Action { get; set; } = string.Empty;
    public string? Param { get; set; }
    public List<AppIrNamedExpr>? Payload { get; set; }
}

/// <summary>Call to another view/helper method: <c>self selector args</c>.</summary>
public sealed class AppIrViewRefExpr : AppIrExpr
{
    public string Selector { get; set; } = string.Empty;
    public List<AppIrExpr> Args { get; set; } = new();
}

public sealed class AppIrMatchExpr : AppIrExpr
{
    public AppIrExpr On { get; set; } = new AppIrLiteralExpr();
    public List<AppIrMatchCase> Cases { get; set; } = new();
}

/// <summary><see cref="Value"/> is the symbol matched; <c>_</c> is the default case.</summary>
public sealed class AppIrMatchCase
{
    public string Value { get; set; } = string.Empty;
    public AppIrExpr Body { get; set; } = new AppIrLiteralExpr();
}

public sealed class AppIrRawExpr : AppIrExpr
{
    /// <summary><c>talkdsl</c> (printable) or a foreign language kept as metadata (e.g. <c>csharp</c>).</summary>
    public string? Lang { get; set; }
    public string Code { get; set; } = string.Empty;
}

public sealed class AppIrView
{
    /// <summary>Method selector, e.g. <c>view:dispatch:</c>.</summary>
    public string Name { get; set; } = string.Empty;
    public List<string> Parameters { get; set; } = new();
    public AppIrExpr Root { get; set; } = new AppIrLiteralExpr();
}

public sealed class AppIrViewModel
{
    public string Name { get; set; } = string.Empty;
    public string? Page { get; set; }
    public List<string> Properties { get; set; } = new();
    public List<AppIrCommandBinding> Commands { get; set; } = new();
}

public sealed class AppIrCommandBinding
{
    public string Name { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string? Parameter { get; set; }
}

public sealed class AppIrFile
{
    /// <summary>Path relative to the TalkDSL project root, with forward slashes.</summary>
    public string Path { get; set; } = string.Empty;
    public List<AppIrFileItem> Items { get; set; } = new();
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "item")]
[JsonDerivedType(typeof(AppIrTextItem), "text")]
[JsonDerivedType(typeof(AppIrClassItem), "class")]
[JsonDerivedType(typeof(AppIrMethodItem), "method")]
public abstract class AppIrFileItem;

/// <summary>Verbatim text between definitions (comments, blank lines).</summary>
public sealed class AppIrTextItem : AppIrFileItem
{
    public string Text { get; set; } = string.Empty;
}

public sealed class AppIrClassItem : AppIrFileItem
{
    public string Name { get; set; } = string.Empty;
    public string Superclass { get; set; } = string.Empty;
    public List<string> InstanceVariables { get; set; } = new();
    public List<string> ClassVariables { get; set; } = new();
    /// <summary>Original definition text, reused when the fields above still match it.</summary>
    public string? Source { get; set; }
}

public sealed class AppIrMethodItem : AppIrFileItem
{
    public string Class { get; set; } = string.Empty;
    public bool ClassSide { get; set; }
    public string Selector { get; set; } = string.Empty;
    public List<string> Parameters { get; set; } = new();
    public string? Protocol { get; set; }
    /// <summary><c>raw</c>, <c>init</c>, <c>update</c> or <c>view</c>. Non-raw bodies are printed from <see cref="AppIrDocument.App"/>.</summary>
    public string Role { get; set; } = "raw";
    /// <summary>Full method text. Required for <c>raw</c> methods; for structured roles it is the original
    /// formatting, printed only while it is equivalent to the structured content.</summary>
    public string? Source { get; set; }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppIrDocument))]
public sealed partial class AppIrJsonContext : JsonSerializerContext;

public static class AppIrJson
{
    public static string Serialize(AppIrDocument document)
        => JsonSerializer.Serialize(document, AppIrJsonContext.Default.AppIrDocument) + "\n";

    public static AppIrDocument Deserialize(string json)
        => JsonSerializer.Deserialize(json, AppIrJsonContext.Default.AppIrDocument)
           ?? throw new JsonException("Empty AppIr document.");

    public static AppIrDocument Load(string path) => Deserialize(File.ReadAllText(path));

    public static void Save(AppIrDocument document, string path) => File.WriteAllText(path, Serialize(document));
}
