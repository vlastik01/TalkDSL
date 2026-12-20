namespace St2Native.Core.AppIr;

public enum AppIrExecutionMode
{
    Sync,
    Async,
    EventStream
}

/// <summary>
/// Closed error domain enum for all canonical AppIr primitive contracts.
/// Raw platform exceptions (Exception, Throwable, NSError) never appear in IR contracts.
/// </summary>
public enum AppIrErrorKind
{
    None = 0,
    InvalidArgument = 1,
    NotFound = 2,
    PermissionDenied = 3,
    Cancelled = 4,
    Timeout = 5,
    NetworkError = 6,
    HttpStatusError = 7,
    IoError = 8,
    CryptoError = 9,
    FormatError = 10,
    UnsupportedOperation = 11
}

public sealed record AppIrParameter(string Name, AppIrType Type);

public sealed record AppIrSchema(IReadOnlyList<AppIrParameter> Parameters)
{
    public static readonly AppIrSchema Empty = new(Array.Empty<AppIrParameter>());

    public static AppIrSchema Of(params AppIrParameter[] parameters) => new(parameters);
}

/// <summary>
/// Canonical, language-neutral contract for a TalkDSL primitive.
/// Explicitly specifies QualifiedName, IsPure, ExecutionMode, InputSchema,
/// OutputSchema (Result&lt;T, ErrorKind&gt;), and closed ErrorKinds.
/// </summary>
public sealed record AppIrPrimitiveContract(
    string QualifiedName,
    string ReceiverType,
    string Selector,
    bool IsPure,
    AppIrExecutionMode ExecutionMode,
    AppIrSchema InputSchema,
    AppIrResultType OutputSchema,
    IReadOnlyList<AppIrErrorKind> ErrorKinds)
{
    public int Arity => InputSchema.Parameters.Count;

    public AppIrType OkType => OutputSchema.OkType;

    public static AppIrPrimitiveContract Create(
        string qualifiedName,
        string receiverType,
        string selector,
        bool isPure,
        AppIrExecutionMode executionMode,
        AppIrSchema inputSchema,
        AppIrType okType,
        params AppIrErrorKind[] errorKinds)
    {
        var closedErrors = errorKinds.Length > 0
            ? errorKinds.Distinct().ToArray()
            : new[] { AppIrErrorKind.None };
        var resultSchema = new AppIrResultType(okType, closedErrors);
        return new AppIrPrimitiveContract(
            QualifiedName: qualifiedName,
            ReceiverType: receiverType,
            Selector: selector,
            IsPure: isPure,
            ExecutionMode: executionMode,
            InputSchema: inputSchema,
            OutputSchema: resultSchema,
            ErrorKinds: closedErrors);
    }
}
