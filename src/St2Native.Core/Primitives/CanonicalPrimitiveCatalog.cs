using St2Native.Core.AppIr;
using St2Native.Core.Emitters;

namespace St2Native.Core.Primitives;

/// <summary>
/// Authoritative closed-world registry of canonical TalkDSL primitive contracts.
/// Every primitive defines language-neutral AppIr schema types, explicit IsPure,
/// ExecutionMode (Sync | Async | EventStream), and closed ErrorKind sets.
/// </summary>
public sealed class CanonicalPrimitiveCatalog
{
    public static CanonicalPrimitiveCatalog BuiltIn { get; } = new(BuildBuiltInContracts());

    private readonly IReadOnlyList<AppIrPrimitiveContract> _contracts;
    private readonly Dictionary<(string Receiver, string Selector), AppIrPrimitiveContract> _byCallKey;
    private readonly Dictionary<string, AppIrPrimitiveContract> _byQualifiedName;
    private readonly HashSet<string> _primitiveReceivers;

    public IReadOnlyList<AppIrPrimitiveContract> All => _contracts;

    public CanonicalPrimitiveCatalog(IEnumerable<AppIrPrimitiveContract> contracts)
    {
        _contracts = contracts.ToList();
        _byCallKey = new Dictionary<(string, string), AppIrPrimitiveContract>(new CallKeyComparer());
        _byQualifiedName = new Dictionary<string, AppIrPrimitiveContract>(StringComparer.Ordinal);
        _primitiveReceivers = new HashSet<string>(StringComparer.Ordinal);

        foreach (var c in _contracts)
        {
            _byCallKey[(c.ReceiverType, c.Selector)] = c;
            _byQualifiedName[c.QualifiedName] = c;
            _primitiveReceivers.Add(c.ReceiverType);
        }
    }

    public bool IsPrimitiveReceiver(string receiverType)
        => !string.IsNullOrWhiteSpace(receiverType) && _primitiveReceivers.Contains(receiverType);

    public bool TryGetByCall(string receiverType, string selector, out AppIrPrimitiveContract contract)
        => _byCallKey.TryGetValue((receiverType, selector), out contract!);

    public bool TryGetByQualifiedName(string qualifiedName, out AppIrPrimitiveContract contract)
        => _byQualifiedName.TryGetValue(qualifiedName, out contract!);

    public IReadOnlyList<AppIrPrimitiveContract> ForReceiver(string receiverType)
        => _contracts
            .Where(c => string.Equals(c.ReceiverType, receiverType, StringComparison.OrdinalIgnoreCase))
            .ToList();

    /// <summary>
    /// Builds a catalog merging all built-in canonical primitives with any additional
    /// interop rules declared in <c>talkdsl.interop.json</c>.
    /// </summary>
    public static CanonicalPrimitiveCatalog FromInteropConfig(InteropConfig? config)
    {
        if (config is null || config.Mappings.Count == 0)
            return BuiltIn;

        var merged = new List<AppIrPrimitiveContract>(BuiltIn.All);
        var seen = merged
            .Select(c => (c.ReceiverType.ToLowerInvariant(), c.Selector))
            .ToHashSet();

        foreach (var rule in config.Mappings)
        {
            if (string.IsNullOrWhiteSpace(rule.ReceiverType) || string.IsNullOrWhiteSpace(rule.Selector))
                continue;

            var key = (rule.ReceiverType.ToLowerInvariant(), rule.Selector);
            if (seen.Contains(key) && string.IsNullOrWhiteSpace(rule.QualifiedName))
                continue;

            var contract = BuildContractFromInteropRule(rule);
            if (seen.Contains(key))
            {
                var existing = merged.First(c =>
                    string.Equals(c.ReceiverType, rule.ReceiverType, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(c.Selector, rule.Selector, StringComparison.Ordinal));
                // Lookups are ordinal: keep the receiver casing .st code already calls.
                contract = contract with { ReceiverType = existing.ReceiverType };
                merged.Remove(existing);
            }
            merged.Add(contract);
            seen.Add(key);
        }

        return new CanonicalPrimitiveCatalog(merged);
    }

    private static AppIrPrimitiveContract BuildContractFromInteropRule(SelectorMappingRule rule)
    {
        var arity = rule.Selector.Count(c => c == ':');
        var parameters = new List<AppIrParameter>(arity);
        var rawInputs = rule.InputTypes ?? new List<string>();
        for (int i = 0; i < arity; i++)
        {
            var rawType = i < rawInputs.Count ? rawInputs[i] : "String";
            if (!AppIrTypeNormalizer.TryParseCanonical(rawType, out var parsedType, out var err) || parsedType is null)
                throw new InvalidOperationException(
                    $"Invalid input type '{rawType}' on interop primitive {rule.ReceiverType}>>{rule.Selector}: {err}");
            parameters.Add(new AppIrParameter($"arg{i}", parsedType));
        }

        var rawOutput = string.IsNullOrWhiteSpace(rule.OutputType) ? "String" : rule.OutputType;
        if (!AppIrTypeNormalizer.TryParseCanonical(rawOutput, out var okType, out var outErr) || okType is null)
            throw new InvalidOperationException(
                $"Invalid output type '{rawOutput}' on interop primitive {rule.ReceiverType}>>{rule.Selector}: {outErr}");

        var mode = Enum.TryParse<AppIrExecutionMode>(rule.ExecutionMode, ignoreCase: true, out var parsedMode)
            ? parsedMode
            : AppIrExecutionMode.Sync;

        var errors = (rule.ErrorKinds ?? new List<string>())
            .Select(e => Enum.TryParse<AppIrErrorKind>(e, ignoreCase: true, out var k)
                ? k
                : throw new InvalidOperationException(
                    $"Unknown AppIrErrorKind '{e}' on interop primitive {rule.ReceiverType}>>{rule.Selector}."))
            .ToArray();
        if (errors.Length == 0)
            errors = new[] { AppIrErrorKind.InvalidArgument };

        var qname = string.IsNullOrWhiteSpace(rule.QualifiedName)
            ? DefaultInteropQualifiedName(rule.ReceiverType, rule.Selector)
            : rule.QualifiedName.Trim();

        return AppIrPrimitiveContract.Create(
            qualifiedName: qname,
            receiverType: rule.ReceiverType,
            selector: rule.Selector,
            isPure: rule.IsPure ?? false,
            executionMode: mode,
            inputSchema: new AppIrSchema(parameters),
            okType: okType,
            errorKinds: errors);
    }

    /// <summary>
    /// <c>io.talkdsl.interop.{receiver}.{Selector}</c>, shaped to pass <c>PrimitiveContractValidator</c>'s
    /// qualified-name pattern (lowercase namespace segments, final segment starting uppercase).
    /// </summary>
    internal static string DefaultInteropQualifiedName(string receiverType, string selector)
    {
        var name = selector.Replace(':', '_');
        return $"io.talkdsl.interop.{receiverType.ToLowerInvariant()}.{char.ToUpperInvariant(name[0])}{name[1..]}";
    }

    private static IReadOnlyList<AppIrPrimitiveContract> BuildBuiltInContracts() => new[]
    {
        // --- HTTP primitives (Async, Impure) ---
        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.http.Get",
            receiverType: "Http",
            selector: "get:",
            isPure: false,
            executionMode: AppIrExecutionMode.Async,
            inputSchema: AppIrSchema.Of(new AppIrParameter("url", AppIrTypes.String)),
            okType: AppIrTypes.String,
            AppIrErrorKind.InvalidArgument, AppIrErrorKind.NetworkError, AppIrErrorKind.HttpStatusError, AppIrErrorKind.Timeout, AppIrErrorKind.Cancelled),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.http.GetBytes",
            receiverType: "Http",
            selector: "getBytes:",
            isPure: false,
            executionMode: AppIrExecutionMode.Async,
            inputSchema: AppIrSchema.Of(new AppIrParameter("url", AppIrTypes.String)),
            okType: AppIrTypes.Bytes,
            AppIrErrorKind.InvalidArgument, AppIrErrorKind.NetworkError, AppIrErrorKind.HttpStatusError, AppIrErrorKind.Timeout, AppIrErrorKind.Cancelled),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.http.Post",
            receiverType: "Http",
            selector: "post:headers:body:",
            isPure: false,
            executionMode: AppIrExecutionMode.Async,
            inputSchema: AppIrSchema.Of(
                new AppIrParameter("url", AppIrTypes.String),
                new AppIrParameter("headers", AppIrTypes.Map(AppIrTypes.String)),
                new AppIrParameter("body", AppIrTypes.String)),
            okType: AppIrTypes.String,
            AppIrErrorKind.InvalidArgument, AppIrErrorKind.NetworkError, AppIrErrorKind.HttpStatusError, AppIrErrorKind.Timeout, AppIrErrorKind.Cancelled),

        // --- Launcher (Async, Impure): MAUI Launcher.OpenAsync / Device.OpenUri ---
        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.os.OpenUrl",
            receiverType: "Launcher",
            selector: "openUrl:",
            isPure: false,
            executionMode: AppIrExecutionMode.Async,
            inputSchema: AppIrSchema.Of(new AppIrParameter("url", AppIrTypes.String)),
            okType: AppIrTypes.Bool,
            AppIrErrorKind.InvalidArgument, AppIrErrorKind.UnsupportedOperation, AppIrErrorKind.PermissionDenied),

        // --- OS / Environment primitives (Sync, Impure) ---
        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.os.Env",
            receiverType: "Os",
            selector: "env:",
            isPure: false,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Of(new AppIrParameter("name", AppIrTypes.String)),
            okType: AppIrTypes.Optional(AppIrTypes.String),
            AppIrErrorKind.InvalidArgument, AppIrErrorKind.PermissionDenied),

        // --- Transcript / Console IO primitives (Sync, Impure) ---
        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.io.TranscriptShow",
            receiverType: "Transcript",
            selector: "show:",
            isPure: false,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Of(new AppIrParameter("message", AppIrTypes.String)),
            okType: AppIrTypes.Unit,
            AppIrErrorKind.IoError),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.io.TranscriptShowCr",
            receiverType: "Transcript",
            selector: "showCr:",
            isPure: false,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Of(new AppIrParameter("message", AppIrTypes.String)),
            okType: AppIrTypes.Unit,
            AppIrErrorKind.IoError),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.io.TranscriptCr",
            receiverType: "Transcript",
            selector: "cr",
            isPure: false,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Empty,
            okType: AppIrTypes.Unit,
            AppIrErrorKind.IoError),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.io.TranscriptClear",
            receiverType: "Transcript",
            selector: "clear",
            isPure: false,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Empty,
            okType: AppIrTypes.Unit,
            AppIrErrorKind.IoError),

        // --- Nondeterministic Random primitives (Sync, Impure) ---
        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.random.RgbHex",
            receiverType: "Random",
            selector: "rgbHex",
            isPure: false,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Empty,
            okType: AppIrTypes.String,
            AppIrErrorKind.None),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.random.RandomRgbHex",
            receiverType: "Random",
            selector: "randomRgbHex",
            isPure: false,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Empty,
            okType: AppIrTypes.String,
            AppIrErrorKind.None),

        // --- File / Folder Picker primitives (Async, Impure) ---
        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.storage.PickFolder",
            receiverType: "FolderPicker",
            selector: "pick",
            isPure: false,
            executionMode: AppIrExecutionMode.Async,
            inputSchema: AppIrSchema.Empty,
            okType: AppIrTypes.Optional(AppIrTypes.String),
            AppIrErrorKind.Cancelled, AppIrErrorKind.PermissionDenied, AppIrErrorKind.IoError),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.storage.PickFolderInitial",
            receiverType: "FolderPicker",
            selector: "pickInitial:",
            isPure: false,
            executionMode: AppIrExecutionMode.Async,
            inputSchema: AppIrSchema.Of(new AppIrParameter("initialPath", AppIrTypes.Optional(AppIrTypes.String))),
            okType: AppIrTypes.Optional(AppIrTypes.String),
            AppIrErrorKind.InvalidArgument, AppIrErrorKind.Cancelled, AppIrErrorKind.PermissionDenied, AppIrErrorKind.IoError),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.storage.CountFiles",
            receiverType: "FolderPicker",
            selector: "countFiles:",
            isPure: false,
            executionMode: AppIrExecutionMode.Async,
            inputSchema: AppIrSchema.Of(new AppIrParameter("folderPath", AppIrTypes.String)),
            okType: AppIrTypes.Int64,
            AppIrErrorKind.InvalidArgument, AppIrErrorKind.NotFound, AppIrErrorKind.PermissionDenied, AppIrErrorKind.IoError),

        // --- Speech primitives (EventStream / Async / Sync) ---
        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.speech.Listen",
            receiverType: "SpeechToText",
            selector: "startLocale:onDevice:",
            isPure: false,
            executionMode: AppIrExecutionMode.EventStream,
            inputSchema: AppIrSchema.Of(
                new AppIrParameter("locale", AppIrTypes.String),
                new AppIrParameter("onDevice", AppIrTypes.Bool)),
            okType: AppIrTypes.String,
            AppIrErrorKind.InvalidArgument, AppIrErrorKind.PermissionDenied, AppIrErrorKind.Cancelled, AppIrErrorKind.UnsupportedOperation, AppIrErrorKind.IoError),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.speech.Stop",
            receiverType: "SpeechToText",
            selector: "stop",
            isPure: false,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Empty,
            okType: AppIrTypes.Unit,
            AppIrErrorKind.UnsupportedOperation),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.speech.Locales",
            receiverType: "SpeechToText",
            selector: "locales",
            isPure: true,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Empty,
            okType: AppIrTypes.List(AppIrTypes.String),
            AppIrErrorKind.None),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.speech.Speak",
            receiverType: "TextToSpeech",
            selector: "speak:",
            isPure: false,
            executionMode: AppIrExecutionMode.Async,
            inputSchema: AppIrSchema.Of(new AppIrParameter("text", AppIrTypes.String)),
            okType: AppIrTypes.Unit,
            AppIrErrorKind.InvalidArgument, AppIrErrorKind.Cancelled, AppIrErrorKind.UnsupportedOperation),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.speech.SpeakLocale",
            receiverType: "TextToSpeech",
            selector: "speak:locale:",
            isPure: false,
            executionMode: AppIrExecutionMode.Async,
            inputSchema: AppIrSchema.Of(
                new AppIrParameter("text", AppIrTypes.String),
                new AppIrParameter("locale", AppIrTypes.Optional(AppIrTypes.String))),
            okType: AppIrTypes.Unit,
            AppIrErrorKind.InvalidArgument, AppIrErrorKind.Cancelled, AppIrErrorKind.UnsupportedOperation),

        // --- Pure screen layout metrics (Sync, Pure) ---
        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.ui.ScreenWidth",
            receiverType: "Screen",
            selector: "width",
            isPure: true,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Empty,
            okType: AppIrTypes.Int64,
            AppIrErrorKind.None),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.ui.ScreenHeight",
            receiverType: "Screen",
            selector: "height",
            isPure: true,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Empty,
            okType: AppIrTypes.Int64,
            AppIrErrorKind.None),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.ui.ScreenOrientation",
            receiverType: "Screen",
            selector: "orientation",
            isPure: true,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Empty,
            okType: AppIrTypes.String,
            AppIrErrorKind.None),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.ui.ScreenSizeClass",
            receiverType: "Screen",
            selector: "sizeClass",
            isPure: true,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Empty,
            okType: AppIrTypes.String,
            AppIrErrorKind.None),
        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.ui.ScreenPlatform",
            receiverType: "Screen",
            selector: "platform",
            isPure: true,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Empty,
            okType: AppIrTypes.String,
            AppIrErrorKind.None),

        // --- Canonical sample / domain primitives (Pricing, Crypto, Offline Sync) ---
        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.pricing.CalculateTax",
            receiverType: "PricingEngine",
            selector: "calculateTotalFor:taxRate:",
            isPure: true,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Of(
                new AppIrParameter("amount", AppIrTypes.Float64),
                new AppIrParameter("taxRate", AppIrTypes.Float64)),
            okType: AppIrTypes.Float64,
            AppIrErrorKind.InvalidArgument),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.crypto.SealSecret",
            receiverType: "BiometricVault",
            selector: "sealSecret:withSeed:",
            isPure: true,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Of(
                new AppIrParameter("plainText", AppIrTypes.String),
                new AppIrParameter("keySeed", AppIrTypes.String)),
            okType: AppIrTypes.String,
            AppIrErrorKind.InvalidArgument, AppIrErrorKind.CryptoError),

        AppIrPrimitiveContract.Create(
            qualifiedName: "io.talkdsl.sync.EnqueueRecord",
            receiverType: "OfflineSyncEngine",
            selector: "enqueueId:payload:",
            isPure: false,
            executionMode: AppIrExecutionMode.Sync,
            inputSchema: AppIrSchema.Of(
                new AppIrParameter("entityId", AppIrTypes.String),
                new AppIrParameter("payloadJson", AppIrTypes.String)),
            okType: AppIrTypes.String,
            AppIrErrorKind.InvalidArgument, AppIrErrorKind.IoError, AppIrErrorKind.NetworkError)
    };

    private sealed class CallKeyComparer : IEqualityComparer<(string Receiver, string Selector)>
    {
        public bool Equals((string Receiver, string Selector) x, (string Receiver, string Selector) y)
            => string.Equals(x.Receiver, y.Receiver, StringComparison.Ordinal) &&
               string.Equals(x.Selector, y.Selector, StringComparison.Ordinal);

        public int GetHashCode((string Receiver, string Selector) obj)
            => HashCode.Combine(
                StringComparer.Ordinal.GetHashCode(obj.Receiver),
                StringComparer.Ordinal.GetHashCode(obj.Selector));
    }
}
