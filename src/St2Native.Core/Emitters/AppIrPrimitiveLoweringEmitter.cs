using System.Text;
using St2Native.Core.AppIr;
using St2Native.Core.Primitives;

namespace St2Native.Core.Emitters;

/// <summary>
/// Emits canonical language-neutral AppIr value types and strongly typed primitive
/// bindings for Native AOT C#, Swift, and Kotlin from <see cref="CanonicalPrimitiveCatalog"/>.
/// </summary>
public static class AppIrPrimitiveLoweringEmitter
{
    public static string MapCSharpType(AppIrType type) => type switch
    {
        AppIrUnitType => "AppIrUnit",
        AppIrScalarType { ScalarKind: AppIrTypeKind.Bool } => "bool",
        AppIrScalarType { ScalarKind: AppIrTypeKind.Int64 } => "long",
        AppIrScalarType { ScalarKind: AppIrTypeKind.Float64 } => "double",
        AppIrScalarType { ScalarKind: AppIrTypeKind.String } => "string",
        AppIrScalarType { ScalarKind: AppIrTypeKind.Bytes } => "byte[]",
        AppIrOptionalType opt => $"AppIrOptional<{MapCSharpType(opt.Element)}>",
        AppIrListType list => $"IReadOnlyList<{MapCSharpType(list.Element)}>",
        AppIrMapType map => $"IReadOnlyDictionary<string, {MapCSharpType(map.Value)}>",
        AppIrResultType res => $"AppIrResult<{MapCSharpType(res.OkType)}>",
        AppIrRecordType rec => rec.Name,
        AppIrUnionType u => u.Name,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported AppIrType.")
    };

    public static string MapSwiftType(AppIrType type) => type switch
    {
        AppIrUnitType => "AppIrUnit",
        AppIrScalarType { ScalarKind: AppIrTypeKind.Bool } => "Bool",
        AppIrScalarType { ScalarKind: AppIrTypeKind.Int64 } => "Int64",
        AppIrScalarType { ScalarKind: AppIrTypeKind.Float64 } => "Double",
        AppIrScalarType { ScalarKind: AppIrTypeKind.String } => "String",
        AppIrScalarType { ScalarKind: AppIrTypeKind.Bytes } => "Data",
        AppIrOptionalType opt => $"{MapSwiftType(opt.Element)}?",
        AppIrListType list => $"[{MapSwiftType(list.Element)}]",
        AppIrMapType map => $"[String: {MapSwiftType(map.Value)}]",
        AppIrResultType res => $"Result<{MapSwiftType(res.OkType)}, AppIrError>",
        AppIrRecordType rec => rec.Name,
        AppIrUnionType u => u.Name,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported AppIrType.")
    };

    public static string MapKotlinType(AppIrType type) => type switch
    {
        AppIrUnitType => "Unit",
        AppIrScalarType { ScalarKind: AppIrTypeKind.Bool } => "Boolean",
        AppIrScalarType { ScalarKind: AppIrTypeKind.Int64 } => "Long",
        AppIrScalarType { ScalarKind: AppIrTypeKind.Float64 } => "Double",
        AppIrScalarType { ScalarKind: AppIrTypeKind.String } => "String",
        AppIrScalarType { ScalarKind: AppIrTypeKind.Bytes } => "ByteArray",
        AppIrOptionalType opt => $"{MapKotlinType(opt.Element)}?",
        AppIrListType list => $"List<{MapKotlinType(list.Element)}>",
        AppIrMapType map => $"Map<String, {MapKotlinType(map.Value)}>",
        AppIrResultType res => $"AppIrResult<{MapKotlinType(res.OkType)}>",
        AppIrRecordType rec => rec.Name,
        AppIrUnionType u => u.Name,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported AppIrType.")
    };

    /// <summary>
    /// Emits 100% Native AOT-safe C# canonical schema types and direct static primitive bindings
    /// (zero System.Reflection, zero dynamic, zero Activator.CreateInstance).
    /// </summary>
    public static void EmitCSharp(StringBuilder sb, CanonicalPrimitiveCatalog? catalog = null)
    {
        var activeCatalog = catalog ?? CanonicalPrimitiveCatalog.BuiltIn;
        sb.AppendLine("""

// =========================================================================
// Canonical AppIr Primitive Schema Types & Native AOT Bindings
// =========================================================================

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
internal sealed class TalkDslRenderAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
internal sealed class TalkDslUpdateAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
internal sealed class TalkDslPureAttribute : Attribute { }

[AttributeUsage(AttributeTargets.Method, Inherited = false)]
internal sealed class TalkDslPrimitiveAttribute : Attribute
{
    public bool IsPure { get; set; }
}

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

public readonly record struct AppIrUnit
{
    public static readonly AppIrUnit Value = default;
}

public readonly record struct AppIrOptional<T>(bool HasValue, T? Value)
{
    public static AppIrOptional<T> None => new(false, default);
    public static AppIrOptional<T> Some(T value) => new(true, value);
    public static AppIrOptional<T> OfNullable(T? value) => value is null ? None : Some(value);

    public TResult Match<TResult>(Func<T, TResult> onSome, Func<TResult> onNone)
        => HasValue ? onSome(Value!) : onNone();
}

public readonly record struct AppIrResult<T>(bool IsOk, T? Value, AppIrErrorKind Error, string? ErrorDetail)
{
    public static AppIrResult<T> Ok(T value) => new(true, value, AppIrErrorKind.None, null);
    public static AppIrResult<T> Fail(AppIrErrorKind error, string? detail = null) => new(false, default, error, detail);

    public TResult Match<TResult>(Func<T, TResult> onOk, Func<AppIrErrorKind, string?, TResult> onError)
        => IsOk ? onOk(Value!) : onError(Error, ErrorDetail);

    public TalkDSLResult ToRuntimeResult()
        => IsOk ? TalkDSLResult.Ok(Value) : TalkDSLResult.Fail($"{Error}: {ErrorDetail ?? ""}".TrimEnd(':', ' '));
}

public static class TalkDSLPrimitives
{
    private static readonly HttpClient PrimitiveHttpClient = new() { Timeout = TimeSpan.FromSeconds(30) };

    [TalkDslPrimitive(IsPure = true)]
    public static AppIrResult<double> PricingCalculateTax(double amount, double taxRate)
    {
        if (double.IsNaN(amount) || double.IsInfinity(amount) || double.IsNaN(taxRate) || double.IsInfinity(taxRate))
            return AppIrResult<double>.Fail(AppIrErrorKind.InvalidArgument, "Amount and taxRate must be finite.");
        return AppIrResult<double>.Ok(Math.Round(amount * (1.0 + taxRate), 2));
    }

    [TalkDslPrimitive(IsPure = true)]
    public static AppIrResult<string> CryptoSealSecret(string plainText, string keySeed)
    {
        if (plainText is null || keySeed is null)
            return AppIrResult<string>.Fail(AppIrErrorKind.InvalidArgument, "PlainText and keySeed are required.");
        var digest = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(plainText + keySeed));
        return AppIrResult<string>.Ok(Convert.ToBase64String(digest));
    }

    [TalkDslPrimitive(IsPure = false)]
    public static AppIrResult<AppIrOptional<string>> OsEnv(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return AppIrResult<AppIrOptional<string>>.Fail(AppIrErrorKind.InvalidArgument, "Variable name is required.");
        var value = Environment.GetEnvironmentVariable(name);
        return AppIrResult<AppIrOptional<string>>.Ok(AppIrOptional<string>.OfNullable(value));
    }

    [TalkDslPrimitive(IsPure = false)]
    public static AppIrResult<string> SyncEnqueueRecord(string entityId, string payloadJson)
    {
        if (string.IsNullOrWhiteSpace(entityId))
            return AppIrResult<string>.Fail(AppIrErrorKind.InvalidArgument, "EntityId is required.");
        return AppIrResult<string>.Ok($"QUEUED[{entityId}] -> local ({payloadJson})");
    }

    [TalkDslPrimitive(IsPure = false)]
    public static AppIrResult<AppIrUnit> TranscriptShow(string message)
    {
        Console.WriteLine(message);
        return AppIrResult<AppIrUnit>.Ok(AppIrUnit.Value);
    }

    [TalkDslPrimitive(IsPure = true)]
    public static AppIrResult<long> ScreenWidth() => AppIrResult<long>.Ok(1024L);
    [TalkDslPrimitive(IsPure = true)]
    public static AppIrResult<long> ScreenHeight() => AppIrResult<long>.Ok(768L);
    [TalkDslPrimitive(IsPure = true)]
    public static AppIrResult<string> ScreenPlatform() => AppIrResult<string>.Ok("MacCatalyst");
    [TalkDslPrimitive(IsPure = true)]
    public static AppIrResult<IReadOnlyList<string>> SpeechLocales()
        => AppIrResult<IReadOnlyList<string>>.Ok(new[] { "en-US", "en-GB", "de-DE", "fr-FR", "es-ES", "it-IT", "ja-JP", "zh-CN" });

    [TalkDslPrimitive(IsPure = false)]
    public static async Task<AppIrResult<string>> HttpGetAsync(string url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return AppIrResult<string>.Fail(AppIrErrorKind.InvalidArgument, "Invalid URL.");
        try
        {
            using var resp = await PrimitiveHttpClient.GetAsync(uri, cancellationToken).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return AppIrResult<string>.Fail(AppIrErrorKind.HttpStatusError, $"HTTP {(int)resp.StatusCode}");
            var text = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return AppIrResult<string>.Ok(text);
        }
        catch (OperationCanceledException)
        {
            return AppIrResult<string>.Fail(AppIrErrorKind.Cancelled);
        }
        catch (HttpRequestException ex)
        {
            return AppIrResult<string>.Fail(AppIrErrorKind.NetworkError, ex.Message);
        }
    }

    [TalkDslPrimitive(IsPure = false)]
    public static async Task<AppIrResult<byte[]>> HttpGetBytesAsync(string url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return AppIrResult<byte[]>.Fail(AppIrErrorKind.InvalidArgument, "Invalid URL.");
        try
        {
            using var resp = await PrimitiveHttpClient.GetAsync(uri, cancellationToken).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return AppIrResult<byte[]>.Fail(AppIrErrorKind.HttpStatusError, $"HTTP {(int)resp.StatusCode}");
            var bytes = await resp.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return AppIrResult<byte[]>.Ok(bytes);
        }
        catch (OperationCanceledException)
        {
            return AppIrResult<byte[]>.Fail(AppIrErrorKind.Cancelled);
        }
        catch (HttpRequestException ex)
        {
            return AppIrResult<byte[]>.Fail(AppIrErrorKind.NetworkError, ex.Message);
        }
    }

    [TalkDslPrimitive(IsPure = false)]
    public static async Task<AppIrResult<string>> HttpPostAsync(
        string url,
        IReadOnlyDictionary<string, string> headers,
        string body,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return AppIrResult<string>.Fail(AppIrErrorKind.InvalidArgument, "Invalid URL.");
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, uri);
            var contentType = "application/json";
            foreach (var kv in headers)
            {
                if (string.Equals(kv.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                    contentType = kv.Value;
                else
                    req.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
            }
            req.Content = new StringContent(body ?? string.Empty, System.Text.Encoding.UTF8, contentType);
            using var resp = await PrimitiveHttpClient.SendAsync(req, cancellationToken).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return AppIrResult<string>.Fail(AppIrErrorKind.HttpStatusError, $"HTTP {(int)resp.StatusCode}");
            var text = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return AppIrResult<string>.Ok(text);
        }
        catch (OperationCanceledException)
        {
            return AppIrResult<string>.Fail(AppIrErrorKind.Cancelled);
        }
        catch (HttpRequestException ex)
        {
            return AppIrResult<string>.Fail(AppIrErrorKind.NetworkError, ex.Message);
        }
    }
""");

        sb.AppendLine("    public static readonly IReadOnlyList<string> RegisteredContracts = new[]");
        sb.AppendLine("    {");
        foreach (var c in activeCatalog.All)
            sb.AppendLine($"        \"{c.QualifiedName}\",");
        sb.AppendLine("    };");
        sb.AppendLine("}");
    }

    /// <summary>
    /// Emits idiomatic Swift value types (Optional, Swift.Result, Sendable enums/structs)
    /// matching the canonical AppIr primitive contract.
    /// </summary>
    public static void EmitSwift(StringBuilder sb, CanonicalPrimitiveCatalog? catalog = null)
    {
        var activeCatalog = catalog ?? CanonicalPrimitiveCatalog.BuiltIn;
        sb.AppendLine("""

// MARK: - Canonical AppIr Primitive Schema Types & Bindings

public enum AppIrErrorKind: String, Error, Sendable, Equatable, Hashable {
    case none
    case invalidArgument
    case notFound
    case permissionDenied
    case cancelled
    case timeout
    case networkError
    case httpStatusError
    case ioError
    case cryptoError
    case formatError
    case unsupportedOperation
}

public struct AppIrError: Error, Sendable, Equatable {
    public let kind: AppIrErrorKind
    public let detail: String?

    public init(_ kind: AppIrErrorKind, detail: String? = nil) {
        self.kind = kind
        self.detail = detail
    }
}

public struct AppIrUnit: Sendable, Equatable {
    public static let value = AppIrUnit()
    public init() {}
}

public enum TalkDSLPrimitives {
    public static func pricingCalculateTax(amount: Double, taxRate: Double) -> Result<Double, AppIrError> {
        guard amount.isFinite, taxRate.isFinite else {
            return .failure(AppIrError(.invalidArgument, detail: "Amount and taxRate must be finite."))
        }
        let rounded = (amount * (1.0 + taxRate) * 100.0).rounded() / 100.0
        return .success(rounded)
    }

    public static func osEnv(name: String) -> Result<String?, AppIrError> {
        guard !name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            return .failure(AppIrError(.invalidArgument, detail: "Variable name is required."))
        }
        let value: String? = ProcessInfo.processInfo.environment[name]
        return .success(value)
    }

    public static func syncEnqueueRecord(entityId: String, payloadJson: String) -> Result<String, AppIrError> {
        guard !entityId.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            return .failure(AppIrError(.invalidArgument, detail: "EntityId is required."))
        }
        return .success("QUEUED[\(entityId)] -> local (\(payloadJson))")
    }

    public static func transcriptShow(message: String) -> Result<AppIrUnit, AppIrError> {
        print(message)
        return .success(.value)
    }

    public static func screenWidth() -> Result<Int64, AppIrError> { .success(1024) }
    public static func screenHeight() -> Result<Int64, AppIrError> { .success(768) }
    public static func speechLocales() -> Result<[String], AppIrError> {
        .success(["en-US", "en-GB", "de-DE", "fr-FR", "es-ES", "it-IT", "ja-JP", "zh-CN"])
    }

    public static func toRuntimeOption<T>(_ value: T?) -> TalkDSLOption {
        value.map { TalkDSLOption.some($0) } ?? TalkDSLOption.none
    }

    public static func toRuntimeResult<T>(_ result: Result<T, AppIrError>) -> TalkDSLResult {
        switch result {
        case .success(let value):
            return TalkDSLResult.ok(value)
        case .failure(let err):
            return TalkDSLResult.error(err.detail ?? err.kind.rawValue)
        }
    }
""");

        sb.AppendLine("    public static let registeredContracts: [String] = [");
        foreach (var c in activeCatalog.All)
            sb.AppendLine($"        \"{c.QualifiedName}\",");
        sb.AppendLine("    ]");
        sb.AppendLine("}");
    }

    /// <summary>
    /// Emits idiomatic Kotlin value types (nullable Optional, sealed AppIrResult, closed enum AppIrErrorKind)
    /// matching the canonical AppIr primitive contract.
    /// </summary>
    public static void EmitKotlin(StringBuilder sb, CanonicalPrimitiveCatalog? catalog = null)
    {
        var activeCatalog = catalog ?? CanonicalPrimitiveCatalog.BuiltIn;
        sb.AppendLine("""

// =========================================================================
// Canonical AppIr Primitive Schema Types & Bindings
// =========================================================================

enum class AppIrErrorKind {
    NONE,
    INVALID_ARGUMENT,
    NOT_FOUND,
    PERMISSION_DENIED,
    CANCELLED,
    TIMEOUT,
    NETWORK_ERROR,
    HTTP_STATUS_ERROR,
    IO_ERROR,
    CRYPTO_ERROR,
    FORMAT_ERROR,
    UNSUPPORTED_OPERATION
}

data class AppIrError(
    val kind: AppIrErrorKind,
    val detail: String? = null
)

sealed class AppIrResult<out T> {
    data class Ok<out T>(val value: T) : AppIrResult<T>()
    data class Err(val error: AppIrError) : AppIrResult<Nothing>()

    fun toRuntimeResult(): TalkDSLResult = when (this) {
        is Ok -> TalkDSLResult.ok(value)
        is Err -> TalkDSLResult.error(error.detail ?: error.kind.name)
    }
}

object TalkDSLPrimitives {
    fun pricingCalculateTax(amount: Double, taxRate: Double): AppIrResult<Double> {
        if (!amount.isFinite() || !taxRate.isFinite()) {
            return AppIrResult.Err(AppIrError(AppIrErrorKind.INVALID_ARGUMENT, "Amount and taxRate must be finite."))
        }
        val rounded = kotlin.math.round(amount * (1.0 + taxRate) * 100.0) / 100.0
        return AppIrResult.Ok(rounded)
    }

    fun osEnv(name: String): AppIrResult<String?> {
        if (name.isBlank()) {
            return AppIrResult.Err(AppIrError(AppIrErrorKind.INVALID_ARGUMENT, "Variable name is required."))
        }
        val value: String? = System.getenv(name)
        return AppIrResult.Ok(value)
    }

    fun syncEnqueueRecord(entityId: String, payloadJson: String): AppIrResult<String> {
        if (entityId.isBlank()) {
            return AppIrResult.Err(AppIrError(AppIrErrorKind.INVALID_ARGUMENT, "EntityId is required."))
        }
        return AppIrResult.Ok("QUEUED[$entityId] -> local ($payloadJson)")
    }

    fun transcriptShow(message: String): AppIrResult<Unit> {
        println(message)
        return AppIrResult.Ok(Unit)
    }

    fun screenWidth(): AppIrResult<Long> = AppIrResult.Ok(1024L)
    fun screenHeight(): AppIrResult<Long> = AppIrResult.Ok(768L)
    fun speechLocales(): AppIrResult<List<String>> =
        AppIrResult.Ok(listOf("en-US", "en-GB", "de-DE", "fr-FR", "es-ES", "it-IT", "ja-JP", "zh-CN"))

    fun <T> toRuntimeOption(value: T?): TalkDSLOption =
        if (value == null) TalkDSLOption.none else TalkDSLOption.some(value)
""");

        sb.AppendLine("    val registeredContracts: List<String> = listOf(");
        foreach (var c in activeCatalog.All)
            sb.AppendLine($"        \"{c.QualifiedName}\",");
        sb.AppendLine("    )");
        sb.AppendLine("}");
    }
}
