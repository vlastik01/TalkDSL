namespace St2Native.Core.Interpreter;

/// <summary>
/// Built-in Option monad value (<c>Option some: x</c> / <c>Option none</c>).
/// </summary>
public sealed record StOption(bool IsSome, object? Value)
{
    public static readonly StOption None = new(false, null);
    public static StOption Some(object? value) => new(true, value);
    public static StOption OfNullable(object? value) => value is null ? None : Some(value);

    public override string ToString()
        => IsSome ? $"Some({SmalltalkInterpreter.FormatValue(Value)})" : "None";
}

/// <summary>
/// Built-in Result monad value (<c>Result ok: x</c> / <c>Result error: e</c>).
/// </summary>
public sealed record StResult(bool IsOk, object? Value, object? Error)
{
    public static StResult Ok(object? value) => new(true, value, null);
    public static StResult Fail(object? error) => new(false, null, error);

    public override string ToString()
        => IsOk
            ? $"Ok({SmalltalkInterpreter.FormatValue(Value)})"
            : $"Error({SmalltalkInterpreter.FormatValue(Error)})";
}

public enum BuiltInMonadKind
{
    Option,
    Result,
    List
}

/// <summary>
/// Built-in computation expression builder (<c>option</c>/<c>maybe</c>, <c>result</c>, <c>list</c>/<c>seq</c>).
/// </summary>
public sealed record StMonadBuilder(BuiltInMonadKind Kind)
{
    public static readonly StMonadBuilder Option = new(BuiltInMonadKind.Option);
    public static readonly StMonadBuilder Result = new(BuiltInMonadKind.Result);
    public static readonly StMonadBuilder List = new(BuiltInMonadKind.List);

    public override string ToString() => Kind switch
    {
        BuiltInMonadKind.Option => "an OptionBuilder",
        BuiltInMonadKind.Result => "a ResultBuilder",
        BuiltInMonadKind.List => "a ListBuilder",
        _ => "a ComputationBuilder"
    };
}

internal sealed class NativeStBlock : StBlock
{
    private readonly Func<object?[], object?> _fn;

    public NativeStBlock(SmalltalkInterpreter interpreter, Func<object?[], object?> fn)
        : base(new List<string>(), "<native>", new Dictionary<string, object?>(), interpreter)
    {
        _fn = fn;
    }

    public override object? Value(params object?[] args) => _fn(args);
}
