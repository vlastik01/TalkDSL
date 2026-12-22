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
    public const string KernelPackage = "TalkDSL-Kernel";
    public const string MonadsPackage = "TalkDSL-Monads";
    public const string AsyncPackage = "TalkDSL-Async";
    public const string UiPackage = "TalkDSL-UI";

    public static IReadOnlyList<BuiltInClassSpec> All { get; } = BuildCatalog();

    private static readonly Dictionary<string, BuiltInClassSpec> ByName =
        All.ToDictionary(c => c.Name, StringComparer.Ordinal);

    private static readonly HashSet<string> WidgetClassNames =
        All.Where(c => c.IsWidget).Select(c => c.Name).ToHashSet(StringComparer.Ordinal);

    public static IReadOnlyList<string> BuiltInPackages { get; } = new[]
    {
        UiPackage,
        AsyncPackage,
        MonadsPackage,
        KernelPackage
    };

    public static bool TryGet(string name, out BuiltInClassSpec spec)
        => ByName.TryGetValue(name, out spec!);

    public static bool IsBuiltIn(string name) => ByName.ContainsKey(name);

    public static bool IsBuiltInPackage(string? packageName)
        => packageName is UiPackage or AsyncPackage or MonadsPackage or KernelPackage;

    public static bool IsWidgetClass(string name) => WidgetClassNames.Contains(name);

    /// <summary>Selectors whose body is <c>&lt;primitive: #widgetProp&gt;</c>. Emitters must write these as props, not method calls.</summary>
    public static bool IsWidgetProp(string selector) => WidgetPropSelectors.Contains(selector);

    /// <summary>Selectors whose body is <c>&lt;primitive: #widgetFlag&gt;</c>.</summary>
    public static bool IsWidgetFlag(string selector) => WidgetFlagSelectors.Contains(selector);

    private static readonly HashSet<string> WidgetPropSelectors = CollectPrimitiveSelectors("widgetProp");
    private static readonly HashSet<string> WidgetFlagSelectors = CollectPrimitiveSelectors("widgetFlag");

    private static HashSet<string> CollectPrimitiveSelectors(string primitiveName)
    {
        var marker = $"<primitive: #{primitiveName}>";
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var spec in All)
        {
            foreach (var method in spec.Methods)
            {
                if ((method.BodySource ?? "").Contains(marker, StringComparison.Ordinal))
                    set.Add(method.Selector);
            }
        }
        return set;
    }

    public static string? GetSuperclassName(string name)
        => ByName.TryGetValue(name, out var spec) ? spec.SuperclassName : null;

    public static IReadOnlyList<BuiltInClassSpec> GetPackageClasses(string packageName)
        => All.Where(c => c.PackageName == packageName).ToList();

    private static IReadOnlyList<BuiltInClassSpec> BuildCatalog() => new List<BuiltInClassSpec>
    {
        // --- TalkDSL-Kernel ---
        new(
            Name: "SmalltalkObject",
            SuperclassName: null,
            PackageName: KernelPackage,
            InstanceVariableNames: "",
            Comment: "Built-in root class of the TalkDSL object hierarchy.",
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
                    "\"Pause execution in the TalkDSL Debugger at this statement.\"\n    <primitive: #halt>\n    ^ self"),
                M("SmalltalkObject", "haltIf:", "debugging", false,
                    "\"Pause execution in the TalkDSL Debugger when condition is true.\"\n    <primitive: #haltIf>\n    ^ self",
                    "condition"),
                M("SmalltalkObject", "inspect", "debugging", false,
                    "\"Write a formatted inspection of the receiver to the Transcript.\"\n    <primitive: #inspect>\n    ^ self"),
                M("SmalltalkObject", "withCmd:", "mvu-effects", false,
                    "\"Pair this model with a declarative Cmd effect for MVU transitions.\"\n    <primitive: #withCmd>\n    ^ self",
                    "aCmd")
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
                    "model", "dispatch"),
                M("SmalltalkMVUApp", "subscriptions:", "mvu-lifecycle", false,
                    "\"Return declarative recurring Sub effects active for the given model (defaults to Sub none).\"\n    ^ Sub none",
                    "model")
            }),

        new(
            Name: "TalkDSLProject",
            SuperclassName: "SmalltalkObject",
            PackageName: KernelPackage,
            InstanceVariableNames: "",
            Comment: "Built-in declarative project extraction manifest base class.",
            IsWidget: false,
            Methods: new[]
            {
                M("TalkDSLProject", "spec", "project-spec", isClassSide: true,
                    "\"Return a dictionary describing #name, #entryClass, #packages, and #targets.\"\n    ^ #{ }")
            }),

        // --- TalkDSL-Async: First-Class Tasks, Http, and MVU Cmd Effects ---
        new(
            Name: "Task",
            SuperclassName: "SmalltalkObject",
            PackageName: AsyncPackage,
            InstanceVariableNames: "",
            Comment: "First-class uncolored async handle backed by .NET Task, Swift Task, or JVM CompletableFuture.",
            IsWidget: false,
            Methods: new[]
            {
                M("Task", "run:", "instance-creation", isClassSide: true,
                    "\"Schedule a zero-argument block on a background worker and return a Task.\"\n    <primitive: #taskRun>\n    ^ self",
                    "aBlock"),
                M("Task", "delay:", "instance-creation", isClassSide: true,
                    "\"Return a Task that resolves to nil after milliseconds.\"\n    <primitive: #taskDelay>\n    ^ self",
                    "milliseconds"),
                M("Task", "resolved:", "instance-creation", isClassSide: true,
                    "\"Return an already-resolved Task holding value.\"\n    <primitive: #taskResolved>\n    ^ self",
                    "value"),
                M("Task", "rejected:", "instance-creation", isClassSide: true,
                    "\"Return an already-rejected Task holding error.\"\n    <primitive: #taskRejected>\n    ^ self",
                    "error"),
                M("Task", "all:", "combinators", isClassSide: true,
                    "\"Wait for all tasks in taskArray and resolve with an array of their results.\"\n    <primitive: #taskAll>\n    ^ self",
                    "taskArray"),
                M("Task", "then:", "combinators", false,
                    "\"Transform the resolved value with aBlock (auto-flattening if aBlock returns another Task).\"\n    <primitive: #taskThen>\n    ^ self",
                    "aBlock"),
                M("Task", "catch:", "combinators", false,
                    "\"Recover from task rejection by evaluating errorBlock with the error string.\"\n    <primitive: #taskCatch>\n    ^ self",
                    "errorBlock"),
                M("Task", "finally:", "combinators", false,
                    "\"Run cleanupBlock after the task resolves or rejects without changing its outcome.\"\n    <primitive: #taskFinally>\n    ^ self",
                    "cleanupBlock"),
                M("Task", "cancel", "control", false,
                    "\"Request cooperative cancellation of this task.\"\n    <primitive: #taskCancel>\n    ^ self"),
                M("Task", "await", "control", false,
                    "\"Block and return the resolved value (intended for Workspace Print It / CLI eval, not update:model:).\"\n    <primitive: #taskAwait>\n    ^ nil"),
                M("Task", "toCmdOnSuccess:onError:", "mvu-effects", false,
                    "\"Convert this Task into an MVU Cmd that dispatches the message produced by successBlock or errorBlock.\"\n    <primitive: #taskToCmd>\n    ^ self",
                    "successBlock", "errorBlock"),
                M("Task", "toCmdKey:onSuccess:onError:", "mvu-effects", false,
                    "\"Convert this Task into a keyed MVU Cmd (cancels any prior in-flight Cmd with the same key).\"\n    <primitive: #taskToCmdKey>\n    ^ self",
                    "key", "successBlock", "errorBlock")
            }),

        new(
            Name: "Cmd",
            SuperclassName: "SmalltalkObject",
            PackageName: AsyncPackage,
            InstanceVariableNames: "",
            Comment: "Declarative MVU side-effect descriptor returned alongside a model via `model withCmd: aCmd`.",
            IsWidget: false,
            Methods: new[]
            {
                M("Cmd", "none", "instance-creation", isClassSide: true,
                    "\"Return a no-op command.\"\n    <primitive: #cmdNone>\n    ^ self"),
                M("Cmd", "ofMsg:", "instance-creation", isClassSide: true,
                    "\"Return a command that dispatches msg on the next MVU cycle.\"\n    <primitive: #cmdOfMsg>\n    ^ self",
                    "msg"),
                M("Cmd", "dispatch:", "instance-creation", isClassSide: true,
                    "\"Alias for Cmd ofMsg: — enqueue msg on the next MVU cycle.\"\n    <primitive: #cmdOfMsg>\n    ^ self",
                    "msg"),
                M("Cmd", "delay:msg:", "instance-creation", isClassSide: true,
                    "\"Return a command that dispatches msg after milliseconds.\"\n    <primitive: #cmdDelayMsg>\n    ^ self",
                    "milliseconds", "msg"),
                M("Cmd", "delay:dispatch:", "instance-creation", isClassSide: true,
                    "\"Alias for Cmd delay:msg: — dispatch msg after milliseconds.\"\n    <primitive: #cmdDelayMsg>\n    ^ self",
                    "milliseconds", "msg"),
                M("Cmd", "delay:key:msg:", "instance-creation", isClassSide: true,
                    "\"Return a keyed delayed command that can be cancelled or superseded by key.\"\n    <primitive: #cmdDelayKeyMsg>\n    ^ self",
                    "milliseconds", "key", "msg"),
                M("Cmd", "key:delay:dispatch:", "instance-creation", isClassSide: true,
                    "\"Return a keyed delayed command that dispatches msg after milliseconds.\"\n    <primitive: #cmdKeyDelayDispatch>\n    ^ self",
                    "key", "milliseconds", "msg"),
                M("Cmd", "run:onSuccess:onError:", "instance-creation", isClassSide: true,
                    "\"Run workBlock on a background worker and dispatch the message returned by successBlock or errorBlock.\"\n    <primitive: #cmdRun>\n    ^ self",
                    "workBlock", "successBlock", "errorBlock"),
                M("Cmd", "key:run:onSuccess:onError:", "instance-creation", isClassSide: true,
                    "\"Run workBlock on a background worker under key (cancels any prior in-flight Cmd with the same key).\"\n    <primitive: #cmdKeyRun>\n    ^ self",
                    "key", "workBlock", "successBlock", "errorBlock"),
                M("Cmd", "batch:", "combinators", isClassSide: true,
                    "\"Combine an array of Cmd descriptors to execute together.\"\n    <primitive: #cmdBatch>\n    ^ self",
                    "cmdArray"),
                M("Cmd", "cancel:", "control", isClassSide: true,
                    "\"Cancel any in-flight keyed command matching key.\"\n    <primitive: #cmdCancel>\n    ^ self",
                    "key"),
                M("Cmd", "animate:", "chrome", isClassSide: true,
                    "\"Ask the host to play the widget animation registered under animationKey (AnimationBehavior AnimateCommand).\"\n    <primitive: #cmdAnimate>\n    ^ self",
                    "animationKey"),
                M("Cmd", "swipe:to:", "chrome", isClassSide: true,
                    "\"Ask the host to swipe the ScrollView registered under animationKey to Position (same Offset path as a finger swipe).\"\n    <primitive: #cmdSwipeTo>\n    ^ self",
                    "animationKey", "position")
            }),

        new(
            Name: "Sub",
            SuperclassName: "SmalltalkObject",
            PackageName: AsyncPackage,
            InstanceVariableNames: "",
            Comment: "Declarative recurring MVU subscription descriptor returned by `subscriptions: model`.",
            IsWidget: false,
            Methods: new[]
            {
                M("Sub", "none", "instance-creation", isClassSide: true,
                    "\"Return an empty subscription (no active timers or streams).\"\n    <primitive: #subNone>\n    ^ self"),
                M("Sub", "batch:", "combinators", isClassSide: true,
                    "\"Combine an array of Sub descriptors.\"\n    <primitive: #subBatch>\n    ^ self",
                    "subArray"),
                M("Sub", "key:every:dispatch:", "instance-creation", isClassSide: true,
                    "\"Dispatch msg periodically every milliseconds while key remains active in subscriptions:.\"\n    <primitive: #subKeyEveryDispatch>\n    ^ self",
                    "key", "milliseconds", "msg")
            }),

        new(
            Name: "Transition",
            SuperclassName: "SmalltalkObject",
            PackageName: AsyncPackage,
            InstanceVariableNames: "model cmd",
            Comment: "Immutable pair of next MVU model and declarative Cmd created by `model withCmd: aCmd`.",
            IsWidget: false,
            Methods: new[]
            {
                M("Transition", "model", "accessing", false,
                    "\"Return the next immutable model state.\"\n    <primitive: #transitionModel>\n    ^ model"),
                M("Transition", "cmd", "accessing", false,
                    "\"Return the associated Cmd effect.\"\n    <primitive: #transitionCmd>\n    ^ cmd")
            }),

        new(
            Name: "NavStackChrome",
            SuperclassName: "SmalltalkObject",
            PackageName: "Navigation",
            InstanceVariableNames: "",
            Comment:
                "Reusable MVU helpers for NavigationPage-style stacks: #navTransition, Cmd animate: #navPage, Anim slide on scroll body (320ms Flyout chrome). Copy Shared/NavStackChrome.st + Anim.st.",
            IsWidget: false,
            Methods: new[]
            {
                M("NavStackChrome", "navTransitionKey", "navigation-stack", isClassSide: true,
                    "\"Model key for #push / #pop / #none before Cmd animate:.\"\n    ^ #navTransition"),
                M("NavStackChrome", "navAnimationKey", "navigation-stack", isClassSide: true,
                    "\"animationKey: target for scroll body chrome.\"\n    ^ #navPage"),
                M("NavStackChrome", "initFields", "navigation-stack", isClassSide: true,
                    "\"Merge into app init.\"\n    ^ #{ #navTransition -> #none }"),
                M("NavStackChrome", "withNav:model:", "navigation-stack", isClassSide: true,
                    "\"After stack putImmutable:, set navTransition and return withCmd: (Cmd animate:).\"\n    ^ self",
                    "kind", "next"),
                M("NavStackChrome", "navAnimFor:", "navigation-stack", isClassSide: true,
                    "\"Anim slideInFromRight / slideInFromLeft for current transition.\"\n    ^ self",
                    "model"),
                M("NavStackChrome", "applyToScroll:model:", "navigation-stack", isClassSide: true,
                    "\"Wrap ScrollView (nav bar stays outside).\"\n    ^ self",
                    "scroll", "model")
            }),

        new(
            Name: "ModalPageChrome",
            SuperclassName: "SmalltalkObject",
            PackageName: "Navigation",
            InstanceVariableNames: "",
            Comment:
                "Reusable MVU helpers for PushModalAsync / PopModalAsync: #modalTransition, Cmd animate: #modalPage, Anim modalSlideUp / modalSlideDown (320ms). Copy Shared/ModalPageChrome.st + Anim.st.",
            IsWidget: false,
            Methods: new[]
            {
                M("ModalPageChrome", "modalTransitionKey", "modal-navigation", isClassSide: true,
                    "\"Model key for #push / #pop / #none before Cmd animate:.\"\n    ^ #modalTransition"),
                M("ModalPageChrome", "modalAnimationKey", "modal-navigation", isClassSide: true,
                    "\"animationKey: target for the modal page root.\"\n    ^ #modalPage"),
                M("ModalPageChrome", "initFields", "modal-navigation", isClassSide: true,
                    "\"Merge into app init.\"\n    ^ #{ #modalTransition -> #none }"),
                M("ModalPageChrome", "withModal:model:", "modal-navigation", isClassSide: true,
                    "\"After #page putImmutable: to the modal, set modalTransition and Cmd animate:.\"\n    ^ self",
                    "kind", "next"),
                M("ModalPageChrome", "withModalPop:", "modal-navigation", isClassSide: true,
                    "\"Slide down then Cmd delay → #modalPopFinished (keep #page on the modal until then).\"\n    ^ self",
                    "next"),
                M("ModalPageChrome", "modalAnimFor:", "modal-navigation", isClassSide: true,
                    "\"Anim modalSlideUp / modalSlideDown for current transition.\"\n    ^ self",
                    "model"),
                M("ModalPageChrome", "applyToPage:model:", "modal-navigation", isClassSide: true,
                    "\"Wrap the modal page root with animationKey: / animate:.\"\n    ^ self",
                    "page", "model"),
                M("ModalPageChrome", "stackBase:modal:model:", "modal-navigation", isClassSide: true,
                    "\"MAUI PushModalAsync: Overlay with base page under the sliding modal (opaque, no scrim).\"\n    ^ self",
                    "basePage", "modalPage", "model")
            }),

        new(
            Name: "Http",
            SuperclassName: "SmalltalkObject",
            PackageName: AsyncPackage,
            InstanceVariableNames: "",
            Comment: "Built-in cross-platform HTTP client returning Task values (HttpClient / URLSession / java.net.http.HttpClient).",
            IsWidget: false,
            Methods: new[]
            {
                M("Http", "get:", "requests", isClassSide: true,
                    "\"Perform an asynchronous HTTP GET request and return a Task resolving to the response body string.\"\n    <primitive: #httpGet>\n    ^ self",
                    "urlString"),
                M("Http", "getBytes:", "requests", isClassSide: true,
                    "\"Perform an asynchronous HTTP GET and return a Task resolving to a Base64 string of the response body (MAUI GetByteArrayAsync).\"\n    <primitive: #httpGetBytes>\n    ^ self",
                    "urlString"),
                M("Http", "post:headers:body:", "requests", isClassSide: true,
                    "\"POST a string body. headers is a dictionary of request headers. Content-Type is application/json. Returns a Task of the response body.\"\n    <primitive: #httpPost>\n    ^ self",
                    "urlString", "headers", "bodyString")
            }),

        new(
            Name: "Launcher",
            SuperclassName: "SmalltalkObject",
            PackageName: AsyncPackage,
            InstanceVariableNames: "",
            Comment: "Hands a URL to the OS (browser, skype:, mailto:, tel:) — MAUI Launcher.OpenAsync / Xamarin Device.OpenUri. Returns a Task resolving to true.",
            IsWidget: false,
            Methods: new[]
            {
                M("Launcher", "openUrl:", "launching", isClassSide: true,
                    "\"Open urlString with the platform handler (Intent.ACTION_VIEW / UIApplication.open / NSWorkspace / shell). Returns a Task resolving to true.\"\n    <primitive: #openUrl>\n    ^ self",
                    "urlString")
            }),

        new(
            Name: "FolderPicker",
            SuperclassName: "SmalltalkObject",
            PackageName: AsyncPackage,
            InstanceVariableNames: "",
            Comment: "Built-in folder picker (CommunityToolkit FolderPicker). Host opens a native folder dialog; Task resolves to #{ #name -> …. #path -> … }.",
            IsWidget: false,
            Methods: new[]
            {
                M("FolderPicker", "pick", "essentials", isClassSide: true,
                    "\"Open a native folder picker at the default location and return a Task of #{ #name -> …. #path -> … }.\"\n    <primitive: #folderPick>\n    ^ self"),
                M("FolderPicker", "pickInitial:", "essentials", isClassSide: true,
                    "\"Open a native folder picker starting at initialPathOrHint ('userProfile', 'DCIM', or an absolute path).\"\n    <primitive: #folderPickInitial>\n    ^ self",
                    "initialPathOrHint"),
                M("FolderPicker", "countFiles:", "essentials", isClassSide: true,
                    "\"Return a string with the file count in folderPath, or a scoped-storage / error message.\"\n    <primitive: #folderCountFiles>\n    ^ self",
                    "folderPath")
            }),

        new(
            Name: "SpeechToText",
            SuperclassName: "SmalltalkObject",
            PackageName: AsyncPackage,
            InstanceVariableNames: "",
            Comment: "Built-in speech recognition (CommunityToolkit SpeechToText / OfflineSpeechToText). Host streams partials via #speechPartial and resolves the Task to the final transcript.",
            IsWidget: false,
            Methods: new[]
            {
                M("SpeechToText", "startLocale:onDevice:", "essentials", isClassSide: true,
                    "\"Start listening. onDevice true uses offline recognition when available. Returns a Task of the final transcript string.\"\n    <primitive: #speechStartLocaleOnDevice>\n    ^ self",
                    "locale", "onDevice"),
                M("SpeechToText", "stop", "essentials", isClassSide: true,
                    "\"Gracefully stop the active listen session (final transcript still resolves the Task).\"\n    <primitive: #speechStop>\n    ^ self"),
                M("SpeechToText", "locales", "essentials", isClassSide: true,
                    "\"Return a list of common locale ids supported by the Live host.\"\n    <primitive: #speechLocales>\n    ^ #( 'en-US' 'en-GB' 'de-DE' 'fr-FR' )")
            }),

        new(
            Name: "TextToSpeech",
            SuperclassName: "SmalltalkObject",
            PackageName: AsyncPackage,
            InstanceVariableNames: "",
            Comment: "Built-in text-to-speech for SpeechToText Play demos. Host speaks the string (macOS say).",
            IsWidget: false,
            Methods: new[]
            {
                M("TextToSpeech", "speak:", "essentials", isClassSide: true,
                    "\"Speak text asynchronously and return a Task.\"\n    <primitive: #ttsSpeak>\n    ^ self",
                    "text"),
                M("TextToSpeech", "speak:locale:", "essentials", isClassSide: true,
                    "\"Speak text with an optional locale hint and return a Task.\"\n    <primitive: #ttsSpeakLocale>\n    ^ self",
                    "text", "locale")
            }),

        // --- TalkDSL-Monads: F#-style Computation Expressions & Monads ---
        new(
            Name: "Option",
            SuperclassName: "SmalltalkObject",
            PackageName: MonadsPackage,
            InstanceVariableNames: "isSome value",
            Comment: "Built-in Option monad (Some(value) | None). Use with `option { let! x = ... return x }` or `match: #{ #some -> [ :v | ... ]. #none -> [ ... ]. #_ -> [ ... ] }`.",
            IsWidget: false,
            Methods: new[]
            {
                M("Option", "some:", "instance-creation", isClassSide: true,
                    "\"Wrap a value in Some(value).\"\n    <primitive: #optionSome>\n    ^ self",
                    "value"),
                M("Option", "none", "instance-creation", isClassSide: true,
                    "\"Return the None Option singleton.\"\n    <primitive: #optionNone>\n    ^ self"),
                M("Option", "ofNullable:", "instance-creation", isClassSide: true,
                    "\"Return None when value is nil, otherwise Some(value).\"\n    <primitive: #optionOfNullable>\n    ^ self",
                    "value"),
                M("Option", "isSome", "testing", false,
                    "\"Return true if this Option holds a value.\"\n    <primitive: #optionIsSome>\n    ^ false"),
                M("Option", "isNone", "testing", false,
                    "\"Return true if this Option is None.\"\n    <primitive: #optionIsNone>\n    ^ true"),
                M("Option", "value", "accessing", false,
                    "\"Return the wrapped value if Some, or nil if None.\"\n    <primitive: #optionValue>\n    ^ nil"),
                M("Option", "defaultValue:", "accessing", false,
                    "\"Return the wrapped value if Some, otherwise fallback.\"\n    <primitive: #optionDefaultValue>\n    ^ fallback",
                    "fallback"),
                M("Option", "defaultWith:", "accessing", false,
                    "\"Return the wrapped value if Some, otherwise evaluate fallbackBlock.\"\n    <primitive: #optionDefaultWith>\n    ^ fallbackBlock value",
                    "fallbackBlock"),
                M("Option", "map:", "combinators", false,
                    "\"Transform the wrapped value with aBlock if Some; otherwise return None.\"\n    <primitive: #optionMap>\n    ^ self",
                    "aBlock"),
                M("Option", "bind:", "combinators", false,
                    "\"Flat-map the wrapped value with aBlock returning an Option.\"\n    <primitive: #optionBind>\n    ^ self",
                    "aBlock"),
                M("Option", "filter:", "combinators", false,
                    "\"Keep Some only if predicateBlock returns true; otherwise return None.\"\n    <primitive: #optionFilter>\n    ^ self",
                    "predicateBlock"),
                M("Option", "matchSome:none:", "pattern-matching", false,
                    "\"Evaluate someBlock with value if Some, otherwise noneBlock.\"\n    <primitive: #optionMatch>\n    ^ noneBlock value",
                    "someBlock", "noneBlock")
            }),

        new(
            Name: "Result",
            SuperclassName: "SmalltalkObject",
            PackageName: MonadsPackage,
            InstanceVariableNames: "isOk value error",
            Comment: "Built-in Result monad (Ok(value) | Error(err)) for railway-oriented error handling. Use with `result { let! x = ... return x }`.",
            IsWidget: false,
            Methods: new[]
            {
                M("Result", "ok:", "instance-creation", isClassSide: true,
                    "\"Create a successful Ok(value) Result.\"\n    <primitive: #resultOk>\n    ^ self",
                    "value"),
                M("Result", "error:", "instance-creation", isClassSide: true,
                    "\"Create a failed Error(err) Result.\"\n    <primitive: #resultError>\n    ^ self",
                    "err"),
                M("Result", "isOk", "testing", false,
                    "\"Return true if this Result is Ok.\"\n    <primitive: #resultIsOk>\n    ^ false"),
                M("Result", "isError", "testing", false,
                    "\"Return true if this Result is Error.\"\n    <primitive: #resultIsError>\n    ^ false"),
                M("Result", "value", "accessing", false,
                    "\"Return the Ok value, or nil if Error.\"\n    <primitive: #resultValue>\n    ^ nil"),
                M("Result", "error", "accessing", false,
                    "\"Return the Error payload, or nil if Ok.\"\n    <primitive: #resultErrorValue>\n    ^ nil"),
                M("Result", "defaultValue:", "accessing", false,
                    "\"Return the Ok value if Ok, otherwise fallback.\"\n    <primitive: #resultDefaultValue>\n    ^ fallback",
                    "fallback"),
                M("Result", "map:", "combinators", false,
                    "\"Transform the Ok value with aBlock; pass Error through unchanged.\"\n    <primitive: #resultMap>\n    ^ self",
                    "aBlock"),
                M("Result", "mapError:", "combinators", false,
                    "\"Transform the Error payload with aBlock; pass Ok through unchanged.\"\n    <primitive: #resultMapError>\n    ^ self",
                    "aBlock"),
                M("Result", "bind:", "combinators", false,
                    "\"Chain another Result-returning block when Ok; short-circuit on Error.\"\n    <primitive: #resultBind>\n    ^ self",
                    "aBlock"),
                M("Result", "matchOk:error:", "pattern-matching", false,
                    "\"Evaluate okBlock with value if Ok, otherwise errorBlock with error.\"\n    <primitive: #resultMatch>\n    ^ errorBlock value: self error",
                    "okBlock", "errorBlock")
            }),

        new(
            Name: "ComputationBuilder",
            SuperclassName: "SmalltalkObject",
            PackageName: MonadsPackage,
            InstanceVariableNames: "",
            Comment: "Base class for F#-style computation expression builders (`myBuilder { let! x = ... return x }`). Subclass and override `bind:do:` and `return:` to define custom monads.",
            IsWidget: false,
            Methods: new[]
            {
                M("ComputationBuilder", "bind:do:", "monad-protocol", false,
                    "\"Desugaring target for `let! x = m` and `do! m`.\"\n    ^ continuation value: m",
                    "m", "continuation"),
                M("ComputationBuilder", "return:", "monad-protocol", false,
                    "\"Desugaring target for `return value`.\"\n    ^ value",
                    "value"),
                M("ComputationBuilder", "returnFrom:", "monad-protocol", false,
                    "\"Desugaring target for `return! m`.\"\n    ^ m",
                    "m"),
                M("ComputationBuilder", "zero", "monad-protocol", false,
                    "\"Desugaring target for empty computation or unmatched branch.\"\n    ^ nil"),
                M("ComputationBuilder", "yield:", "monad-protocol", false,
                    "\"Desugaring target for `yield value`.\"\n    ^ self return: value",
                    "value"),
                M("ComputationBuilder", "yieldFrom:", "monad-protocol", false,
                    "\"Desugaring target for `yield! m`.\"\n    ^ self returnFrom: m",
                    "m"),
                M("ComputationBuilder", "combine:with:", "monad-protocol", false,
                    "\"Combine a preceding monadic result with a delayed continuation block.\"\n    ^ self bind: first do: [ :_ | secondBlock value ]",
                    "first", "secondBlock"),
                M("ComputationBuilder", "for:do:", "monad-protocol", false,
                    "\"Desugaring target for `for! x in collection`.\"\n    <primitive: #monadFor>\n    ^ self zero",
                    "collection", "bodyBlock"),
                M("ComputationBuilder", "merge:with:do:", "monad-protocol", false,
                    "\"Desugaring target for applicative `let! a = m1` + `and! b = m2`.\"\n    ^ self bind: first do: [ :a | self bind: second do: [ :b | continuation value: a value: b ] ]",
                    "first", "second", "continuation")
            }),

        new(
            Name: "OptionBuilder",
            SuperclassName: "ComputationBuilder",
            PackageName: MonadsPackage,
            InstanceVariableNames: "",
            Comment: "Built-in Option computation expression builder (global shortcut: `option { ... }` or `maybe { ... }`).",
            IsWidget: false,
            Methods: new[]
            {
                M("OptionBuilder", "bind:do:", "monad-protocol", false,
                    "\"Short-circuit on None; unwrap Some and pass to continuation.\"\n    <primitive: #optionBind>\n    ^ Option none",
                    "m", "continuation"),
                M("OptionBuilder", "return:", "monad-protocol", false,
                    "\"Wrap value in Option some: value.\"\n    ^ Option some: value",
                    "value"),
                M("OptionBuilder", "zero", "monad-protocol", false,
                    "\"Return Option none.\"\n    ^ Option none")
            }),

        new(
            Name: "ResultBuilder",
            SuperclassName: "ComputationBuilder",
            PackageName: MonadsPackage,
            InstanceVariableNames: "",
            Comment: "Built-in Result computation expression builder (global shortcut: `result { ... }`).",
            IsWidget: false,
            Methods: new[]
            {
                M("ResultBuilder", "bind:do:", "monad-protocol", false,
                    "\"Short-circuit on Error; unwrap Ok and pass to continuation.\"\n    <primitive: #resultBind>\n    ^ m",
                    "m", "continuation"),
                M("ResultBuilder", "return:", "monad-protocol", false,
                    "\"Wrap value in Result ok: value.\"\n    ^ Result ok: value",
                    "value"),
                M("ResultBuilder", "zero", "monad-protocol", false,
                    "\"Return Result ok: nil.\"\n    ^ Result ok: nil")
            }),

        new(
            Name: "ListBuilder",
            SuperclassName: "ComputationBuilder",
            PackageName: MonadsPackage,
            InstanceVariableNames: "",
            Comment: "Built-in List/Sequence computation expression builder (global shortcut: `list { ... }` or `seq { ... }`). Supports `let!`, `for!`, `yield`, and `yield!`.",
            IsWidget: false,
            Methods: new[]
            {
                M("ListBuilder", "bind:do:", "monad-protocol", false,
                    "\"Flat-map continuation over every element in list m.\"\n    <primitive: #listBind>\n    ^ #( )",
                    "m", "continuation"),
                M("ListBuilder", "yield:", "monad-protocol", false,
                    "\"Yield a single element list.\"\n    ^ #( value )",
                    "value"),
                M("ListBuilder", "zero", "monad-protocol", false,
                    "\"Return an empty list.\"\n    ^ #( )")
            }),

        // --- TalkDSL-UI: Abstract View & Layout Hierarchy ---
        new(
            Name: "View",
            SuperclassName: "SmalltalkObject",
            PackageName: UiPackage,
            InstanceVariableNames: "padding backgroundColor foregroundColor width height cornerRadius opacity visible",
            Comment: "Abstract base class for all declarative TalkDSL UI views and layouts.",
            IsWidget: false,
            Methods: new[]
            {
                M("View", "new", "instance-creation", isClassSide: true,
                    "\"Construct a new declarative widget node of this View class.\"\n    <primitive: #widgetNew>\n    ^ self"),
                M("View", "padding:", "styling", false,
                    "\"Set inner padding in logical pixels and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("View", "styleClass:", "styling", false,
                    "\"Style class names (#danger, or 'danger big') that styles rules select with .danger.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "names"),
                M("View", "margin:", "styling", false,
                    "\"Outer margin. A number is uniform; 'h,v' or 'l,t,r,b' is a thickness (MAUI Thickness).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "thickness"),
                M("View", "backgroundColor:", "styling", false,
                    "\"Set the background color symbol or hex string and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("View", "foregroundColor:", "styling", false,
                    "\"Set the foreground/text color and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("View", "width:", "sizing", false,
                    "\"Set preferred width in logical pixels and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("View", "maxWidth:", "sizing", false,
                    "\"MAUI MaximumWidthRequest. Caps layout width and wraps Label text.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("View", "onFocus:", "events", false,
                    "\"Zero-arg block when the control receives focus. MAUI Focused / Entry IsFocused trigger.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionBlock"),
                M("View", "onBlur:", "events", false,
                    "\"Zero-arg block when the control loses focus. MAUI Unfocused.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionBlock"),
                M("View", "height:", "sizing", false,
                    "\"Set preferred height in logical pixels and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("View", "cornerRadius:", "styling", false,
                    "\"Set corner rounding radius in logical pixels and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "radius"),
                M("View", "opacity:", "styling", false,
                    "\"Set view opacity between 0.0 and 1.0 and return the receiver.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alpha"),
                M("View", "rotation:", "styling", false,
                    "\"MAUI Rotation in degrees, clockwise, about the view center.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "degrees"),
                M("View", "scale:", "styling", false,
                    "\"MAUI Scale. 1 is identity. Negative values flip the view.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "factor"),
                M("View", "visible:", "layout", false,
                    "\"MAUI IsVisible — false collapses the control (no layout space).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("View", "enabled:", "layout", false,
                    "\"MAUI IsEnabled — false blocks input while state animations run.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("View", "flowDirection:", "layout", false,
                    "\"MAUI FlowDirection (#ltr or #rtl). Hosts mirror the widget when the page is RightToLeft.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "directionSymbol"),
                M("View", "animateOnTap:", "animation", false,
                    "\"Host chrome: play Anim spec (or dict) on tap. Prefer Anim scalePulse / slideUpTo:ms:easing: / fadePulse.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "specDict"),
                M("View", "onLongPress:", "events", false,
                    "\"Zero-arg block after a sustained press (~500ms). MAUI TouchBehavior LongPressCommand.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionBlock"),
                M("View", "hoveredBackgroundColor:", "styling", false,
                    "\"Fill while pointer is over (MAUI TouchBehavior HoveredBackgroundColor). Omit to keep backgroundColor:.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("View", "hoveredScale:", "animation", false,
                    "\"Scale factor while pointer is over / pressed (MAUI TouchBehavior HoveredScale). Default 1.0.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "factor"),
                M("View", "pressedBackgroundColor:", "styling", false,
                    "\"Fill while pressed (MAUI TouchBehavior PressedBackgroundColor or Button Pressed VisualState Background). Held until release.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("View", "pressedOpacity:", "styling", false,
                    "\"Opacity while pressed (MAUI Button Pressed VisualState Opacity, TonalButton 0.7). Held until release.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "opacity"),
                M("View", "pressedRotation:", "animation", false,
                    "\"Degrees of rotation while pressed (MAUI TouchBehavior PressedRotation). Held until release.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "degrees"),
                M("View", "pressAnimationMs:", "animation", false,
                    "\"Duration in ms for pressedBackgroundColor: / pressedRotation: chrome (MAUI DefaultAnimationDuration).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "milliseconds"),
                M("View", "animateOnFocus:", "animation", false,
                    "\"Host chrome: play animation spec when the control gains focus.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "specDict"),
                M("View", "animateOnBlur:", "animation", false,
                    "\"Host chrome: play animation spec when the control loses focus.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "specDict"),
                M("View", "animate:", "animation", false,
                    "\"Default animation spec for animationKey: / Cmd animate: (same dict shape as animateOnTap:).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "specDict"),
                M("View", "animationKey:", "animation", false,
                    "\"Register this widget under a key so Cmd animate: key can trigger its animate: spec.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "keySymbol"),
                M("View", "pageKey:", "navigation", false,
                    "\"Identity of a NavigationPage stack screen. Live rebuilds (does not patch) when this changes so login/main handlers are not leftover.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "keySymbol"),
                M("View", "dock:", "layout", false,
                    "\"When inside a DockPanel, dock to #top, #bottom, #left, or #right. Omit or use #fill/#center for the fill child.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "edgeSymbol"),
                M("View", "rowWeight:", "layout", false,
                    "\"Inside VerticalStack equalChildren: 0 = MAUI Auto row; N>0 = N* star row (default 1).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "n"),
                M("View", "rowAuto:", "layout", false,
                    "\"Inside VerticalStack equalChildren: true → size this row to content (MAUI Auto).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("View", "row:", "layout", false,
                    "\"0-based row inside Grid (MAUI Grid.Row).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "index"),
                M("View", "column:", "layout", false,
                    "\"0-based column inside Grid (MAUI Grid.Column).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "index"),
                M("View", "rowSpan:", "layout", false,
                    "\"How many Grid rows this child occupies (MAUI Grid.RowSpan).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "count"),
                M("View", "columnSpan:", "layout", false,
                    "\"How many Grid columns this child occupies (MAUI Grid.ColumnSpan).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "count"),
                M("View", "userAppTheme:", "appearance", false,
                    "\"Set TalkDSL app theme for AppThemeBinding resolution (#light / #dark). Does not flip Avalonia Fluent chrome.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "themeSymbol"),
                M("View", "backgroundBrushStart:", "styling", false,
                    "\"Vertical page wash start color (with backgroundBrushEnd:).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("View", "backgroundBrushEnd:", "styling", false,
                    "\"Vertical page wash end color (with backgroundBrushStart:).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("View", "verticalAlignment:", "layout", false,
                    "\"Cross-axis alignment inside HorizontalStack (#center, #top, #bottom, #stretch).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol"),
                M("View", "layoutBounds:", "layout", false,
                    "\"MAUI AbsoluteLayout.LayoutBounds as 'x,y' or 'x,y,w,h' (proportional when layoutFlags: #positionProportional).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "boundsString"),
                M("View", "layoutFlags:", "layout", false,
                    "\"MAUI AbsoluteLayout.LayoutFlags (#positionProportional / PositionProportional).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "flagsSymbol")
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

        // --- TalkDSL-UI: Concrete Layouts ---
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
            Name: "Grid",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "columns rows",
            Comment: "MAUI Grid: star rows and columns. Children set row:, column:, rowSpan:, and columnSpan: (0-based).",
            IsWidget: true,
            Methods: new[]
            {
                M("Grid", "columns:", "layout", false,
                    "\"Number of star columns.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "count"),
                M("Grid", "columnWidths:", "layout", false,
                    "\"Column tracks: 4*,3*,30,auto (star, pixel, or auto).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "trackList"),
                M("Grid", "rows:", "layout", false,
                    "\"Number of star rows.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "count"),
                M("Grid", "rowHeights:", "layout", false,
                    "\"Row tracks: auto,*,100 (star, pixel, or auto).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "trackList"),
                M("Grid", "spacing:", "layout", false,
                    "\"Gap in px between rows and columns (MAUI RowSpacing / ColumnSpacing).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("Grid", "add:", "children", false,
                    "\"Place a child. Set row: and column: on the child.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView")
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
            Name: "WrapStack",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "",
            Comment: "MAUI FlexLayout Wrap — flows children left-to-right and wraps to new rows (Avalonia WrapPanel).",
            IsWidget: true,
            Methods: new[]
            {
                M("WrapStack", "spacing:", "layout", false,
                    "\"Gap between wrapped children (horizontal and vertical).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("WrapStack", "add:", "children", false,
                    "\"Append a child; wraps to the next row when the current row is full.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView")
            }),

        new(
            Name: "BugBoard",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "rows cols bugs boardKey boardGeneration",
            Comment: "BugSweeper / minesweeper board — tap flags, double-tap exposes (Live Avalonia host). Remigrate: BundledResolvedGaps/BugBoard.md.",
            IsWidget: true,
            Methods: new[]
            {
                M("BugBoard", "rows:", "layout", false,
                    "\"Number of rows (default 9).\"\n    <primitive: #widgetProp>\n    ^ self", "n"),
                M("BugBoard", "cols:", "layout", false,
                    "\"Number of columns (default 9).\"\n    <primitive: #widgetProp>\n    ^ self", "n"),
                M("BugBoard", "bugs:", "layout", false,
                    "\"Bug count (default 10).\"\n    <primitive: #widgetProp>\n    ^ self", "n"),
                M("BugBoard", "boardKey:", "layout", false,
                    "\"Stable key so the board survives MVU rebuilds.\"\n    <primitive: #widgetProp>\n    ^ self", "key"),
                M("BugBoard", "boardGeneration:", "layout", false,
                    "\"Bump to reset the board (Play again).\"\n    <primitive: #widgetProp>\n    ^ self", "n"),
                M("BugBoard", "height:", "sizing", false,
                    "\"Preferred board height in pixels (square-ish garden bed).\"\n    <primitive: #widgetProp>\n    ^ self", "pixels"),
                M("BugBoard", "onFlagged:", "events", false,
                    "\"Block [:count] when flagged tile count changes.\"\n    <primitive: #widgetProp>\n    ^ self", "block"),
                M("BugBoard", "onStarted:", "events", false,
                    "\"Block [] when the first tile is interacted with.\"\n    <primitive: #widgetProp>\n    ^ self", "block"),
                M("BugBoard", "onEnded:", "events", false,
                    "\"Block [:won] when the game ends.\"\n    <primitive: #widgetProp>\n    ^ self", "block")
            }),

        new(
            Name: "LifeBoard",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "boardKey boardGeneration isRunning",
            Comment: "Conway Game of Life plate — AbsoluteLayout + GameCell (Live Avalonia host). Remigrate: BundledResolvedGaps/LifeBoard.md.",
            IsWidget: true,
            Methods: new[]
            {
                M("LifeBoard", "boardKey:", "layout", false,
                    "\"Stable key so the culture plate survives MVU rebuilds.\"\n    <primitive: #widgetProp>\n    ^ self", "key"),
                M("LifeBoard", "boardGeneration:", "layout", false,
                    "\"Bump to clear the plate (Clear).\"\n    <primitive: #widgetProp>\n    ^ self", "n"),
                M("LifeBoard", "isRunning:", "layout", false,
                    "\"When true, host advances generations every tickMs (default 250).\"\n    <primitive: #widgetProp>\n    ^ self", "aBoolean"),
                M("LifeBoard", "tickMs:", "layout", false,
                    "\"Milliseconds between generations while running (default 250).\"\n    <primitive: #widgetProp>\n    ^ self", "ms"),
                M("LifeBoard", "height:", "sizing", false,
                    "\"Preferred plate height in pixels.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels"),
                M("LifeBoard", "liveColor:", "appearance", false,
                    "\"Alive cell fill (MAUI LiveCell).\"\n    <primitive: #widgetProp>\n    ^ self", "color"),
                M("LifeBoard", "deadColor:", "appearance", false,
                    "\"Dead cell fill (MAUI DeadCell).\"\n    <primitive: #widgetProp>\n    ^ self", "color"),
                M("LifeBoard", "onStopped:", "events", false,
                    "\"Block [] when a run extinguishes (no life left).\"\n    <primitive: #widgetProp>\n    ^ self", "block")
            }),

        new(
            Name: "DockPanel",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "lastChildFill",
            Comment: "Docks children to Top/Bottom/Left/Right edges; the last undocked child fills remaining space (Avalonia DockPanel / MAUI DockLayout).",
            IsWidget: true,
            Methods: new[]
            {
                M("DockPanel", "add:", "children", false,
                    "\"Append a child. Set dock: #top/#bottom/#left/#right on the child; omit dock: (or #fill) on the center/fill child and add it last.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView"),
                M("DockPanel", "equalChildren:", "layout", false,
                    "\"When true, children share width equally (star columns) instead of LastChildFill.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("DockPanel", "lastChildFill:", "layout", false,
                    "\"When true (default), the last child without a dock: edge fills the remaining space.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("DockPanel", "spacing:", "layout", false,
                    "\"Uniform gap between docked regions. 0 stays 0. Unset keeps MAUI DockLayout defaults 15 / 10.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("DockPanel", "horizontalSpacing:", "layout", false,
                    "\"Gap between left/right docked children and the fill region (MAUI HorizontalSpacing).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("DockPanel", "verticalSpacing:", "layout", false,
                    "\"Gap between top/bottom docked children and the fill region (MAUI VerticalSpacing).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("DockPanel", "fillHeight:", "layout", false,
                    "\"When true, the dock fills the parent height so the last child gets the remaining space.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean")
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
            InstanceVariableNames: "elevation backgroundBrushStart backgroundBrushMid backgroundBrushEnd fillKind borderThickness",
            Comment: "Framed container surface with padding, rounded corners, optional elevation, and gradient fills.",
            IsWidget: true,
            Methods: new[]
            {
                M("Card", "add:", "children", false,
                    "\"Add content view inside the card container.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView"),
                M("Card", "elevation:", "styling", false,
                    "\"Set visual drop-shadow elevation depth.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "depth"),
                M("Card", "backgroundBrushStart:", "styling", false,
                    "\"MAUI LinearGradientBrush / RadialGradientBrush start (center) color.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Card", "backgroundBrushMid:", "styling", false,
                    "\"Optional middle GradientStop color for 3-stop MAUI LinearGradientBrush fills.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Card", "backgroundBrushEnd:", "styling", false,
                    "\"MAUI LinearGradientBrush / RadialGradientBrush end (edge) color.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Card", "fillKind:", "styling", false,
                    "\"#radial for StageGlow-style RadialGradientBrush; otherwise linear diagonal.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "kind"),
                M("Card", "borderThickness:", "styling", false,
                    "\"Border stroke thickness (0 hides hairline).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("Card", "strokeDashArray:", "styling", false,
                    "\"MAUI StrokeDashArray as '5,4' (device units). Draws a dashed tape stroke.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "dashGap"),
                M("Card", "shadowColor:", "styling", false,
                    "\"MAUI Shadow.Brush color.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Card", "shadowOpacity:", "styling", false,
                    "\"MAUI Shadow.Opacity (0..1).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "amount"),
                M("Card", "shadowRadius:", "styling", false,
                    "\"MAUI Shadow.Radius (blur).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "blur"),
                M("Card", "shadowOffset:", "styling", false,
                    "\"MAUI Shadow.Offset as 'x,y'.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "xy")
            }),

        new(
            Name: "Overlay",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "width height",
            Comment: "Stacks children in z-order (first = bottom). Sized overlays are MAUI same-cell Grids (AvatarView badges); unsized overlays host ModalLayer sheets.",
            IsWidget: true,
            Methods: new[]
            {
                M("Overlay", "add:", "children", false,
                    "\"Append a layer. Later layers paint above earlier ones.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView"),
                M("Overlay", "width:", "sizing", false,
                    "\"Preferred overlay width (badge / same-cell Grid mode).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("Overlay", "height:", "sizing", false,
                    "\"Preferred overlay height (badge / same-cell Grid mode).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels")
            }),

        new(
            Name: "AbsoluteLayout",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "minHeight width height",
            Comment:
                "MAUI AbsoluteLayout: children use layoutBounds: 'x,y' or 'x,y,w,h' and optional layoutFlags: #positionProportional. Live Avalonia Canvas host.",
            IsWidget: true,
            Methods: new[]
            {
                M("AbsoluteLayout", "add:", "children", false,
                    "\"Append a child positioned by layoutBounds: / layoutFlags:.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView"),
                M("AbsoluteLayout", "minHeight:", "sizing", false,
                    "\"Minimum host height so DemoSurface AbsoluteLayout demos fill remaining space.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("AbsoluteLayout", "width:", "sizing", false,
                    "\"Fixed width (optional).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("AbsoluteLayout", "height:", "sizing", false,
                    "\"Fixed height (optional).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels")
            }),

        new(
            Name: "ModalLayer",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "onDismiss horizontalAlignment verticalAlignment",
            Comment: "Full-bleed dimming scrim with an aligned sheet. Optional onDismiss: light-dismisses when the scrim is tapped (MAUI Popup CanBeDismissedByTappingOutsideOfPopup).",
            IsWidget: true,
            Methods: new[]
            {
                M("ModalLayer", "add:", "children", false,
                    "\"Install the modal sheet (typically one Card).\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "sheetView"),
                M("ModalLayer", "onDismiss:", "events", false,
                    "\"Block run when the scrim is tapped (outside the sheet). Omit to absorb outside taps.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionBlock"),
                M("ModalLayer", "horizontalAlignment:", "layout", false,
                    "\"Sheet horizontal placement (#start #center #end).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol"),
                M("ModalLayer", "verticalAlignment:", "layout", false,
                    "\"Sheet vertical placement (#start/#top #center #end/#bottom).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol")
            }),

        new(
            Name: "RefreshView",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "isRefreshing",
            Comment: "MAUI RefreshView — pointer pull-to-refresh around a ScrollView (HOST_PARITY: RefreshViewPointerPull).",
            IsWidget: true,
            Methods: new[]
            {
                M("RefreshView", "add:", "children", false,
                    "\"Install scrollable content (usually a ScrollView).\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView"),
                M("RefreshView", "isRefreshing:", "state", false,
                    "\"True while the host shows the refresh spinner (MAUI IsRefreshing).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("RefreshView", "onRefresh:", "events", false,
                    "\"Block fired when the user pulls to refresh (MAUI RefreshView.Command).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "refreshBlock")
            }),

        new(
            Name: "SwipeView",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "rightItems",
            Comment: "MAUI SwipeView — swipe content left to reveal rightItems: actions (HOST_PARITY: SwipeViewReveal).",
            IsWidget: true,
            Methods: new[]
            {
                M("SwipeView", "add:", "children", false,
                    "\"Install the row content revealed by default.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView"),
                M("SwipeView", "rightItems:", "children", false,
                    "\"Action chrome revealed by swiping left (MAUI SwipeView.RightItems).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionView")
            }),

        new(
            Name: "ScrollView",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "orientation horizontalScrollBarVisibility verticalScrollBarVisibility",
            Comment: "Scrollable viewport container for content larger than its bounds.",
            IsWidget: true,
            Methods: new[]
            {
                M("ScrollView", "add:", "children", false,
                    "\"Add child content inside the scrollable viewport.\"\n    <primitive: #widgetAddChild>\n    ^ self",
                    "childView"),
                M("ScrollView", "orientation:", "layout", false,
                    "\"Set scroll direction (#vertical or #horizontal).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "axisSymbol"),
                M("ScrollView", "horizontalScrollBarVisibility:", "styling", false,
                    "\"MAUI HorizontalScrollBarVisibility (#default, #always, #never).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "visibilitySymbol"),
                M("ScrollView", "verticalScrollBarVisibility:", "styling", false,
                    "\"MAUI VerticalScrollBarVisibility (#default, #always, #never).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "visibilitySymbol"),
                M("ScrollView", "carouselPosition:", "state", false,
                    "\"0-based IndicatorView position (dot index when carouselDotCount: < page count).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "zeroBasedIndex"),
                M("ScrollView", "carouselDotCount:", "state", false,
                    "\"Visible IndicatorView dots (MAUI MaximumVisible). Scroll progress maps proportionally onto 0..dotCount-1.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "dotCount"),
                M("ScrollView", "onCarouselPosition:", "events", false,
                    "\"Block [:idx | …] when scroll progress crosses a proportional indicator dot.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "indexBlock")
            }),

        new(
            Name: "Flyout",
            SuperclassName: "Layout",
            PackageName: UiPackage,
            InstanceVariableNames: "isOpen paneWidth onDismiss",
            Comment: "Split pane / navigation drawer. flyout: is Children[0] and detail: is Children[1]. Wide viewports show the pane inline; narrow viewports overlay it.",
            IsWidget: true,
            Methods: new[]
            {
                M("Flyout", "flyout:", "children", false,
                    "\"Install the menu/drawer view as Children[0] and return the receiver.\"\n    <primitive: #widgetSetChild>\n    ^ self",
                    "menuView"),
                M("Flyout", "detail:", "children", false,
                    "\"Install the main content view as Children[1] and return the receiver.\"\n    <primitive: #widgetSetChild>\n    ^ self",
                    "contentView"),
                M("Flyout", "isOpen:", "state", false,
                    "\"Bind whether the pane is open (true or false). Wide viewports show an open pane inline; narrow viewports overlay it.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("Flyout", "paneWidth:", "layout", false,
                    "\"Set the open pane width in logical pixels (default 250).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("Flyout", "onDismiss:", "events", false,
                    "\"Attach a zero-argument block dispatched when an overlay pane is dismissed.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionBlock")
            }),

        // --- TalkDSL-UI: Leaf & Data Views ---
        new(
            Name: "ListView",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "items selectedItem spacing",
            Comment: "Renders a vertical list of item values or row views.",
            IsWidget: true,
            Methods: new[]
            {
                M("ListView", "items:", "data", false,
                    "\"Bind an immutable collection of items to display.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "collection"),
                M("ListView", "selectedItem:", "data", false,
                    "\"Highlight the row matching value (MAUI ListView selection).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "value"),
                M("ListView", "spacing:", "layout", false,
                    "\"Set vertical spacing between rendered rows.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("ListView", "onSelect:", "actions", false,
                    "\"Block invoked with the selected row value when a list item is tapped.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionBlock")
            }),

        new(
            Name: "Picker",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "items selectedItem title",
            Comment: "MAUI Picker — compact dropdown (Avalonia ComboBox). items:/selectedItem:/title:/onSelect:.",
            IsWidget: true,
            Methods: new[]
            {
                M("Picker", "items:", "data", false,
                    "\"Immutable collection of selectable string values.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "collection"),
                M("Picker", "selectedItem:", "data", false,
                    "\"Currently selected value (must be in items:).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "value"),
                M("Picker", "title:", "content", false,
                    "\"MAUI Picker.Title — placeholder until an item is selected.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aString"),
                M("Picker", "onSelect:", "actions", false,
                    "\"One-arg block invoked with the newly selected item.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionBlock")
            }),

        new(
            Name: "Label",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "text fontSize bold italic color fontFamily",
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
                M("Label", "fontFamily:", "typography", false,
                    "\"MAUI FontFamily alias (e.g. Lobster, SpecialElite) resolved from project Assets/*.ttf.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "familyName"),
                M("Label", "characterSpacing:", "typography", false,
                    "\"MAUI CharacterSpacing in 1/100 em (2 tracks a typewriter overline).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "hundredthsOfEm"),
                M("Label", "maxLines:", "typography", false,
                    "\"MAUI MaxLines. 1 keeps a dashed rule on one line.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "count"),
                M("Label", "bold", "typography", false,
                    "\"Render label text in bold font weight.\"\n    <primitive: #widgetFlag>\n    ^ self"),
                M("Label", "bold:", "typography", false,
                    "\"Render label text in bold when the boolean is true. Style converters switch this with the model.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("Label", "italic", "typography", false,
                    "\"Render label text in italic style.\"\n    <primitive: #widgetFlag>\n    ^ self"),
                M("Label", "italic:", "typography", false,
                    "\"Render label text in italic when the boolean is true. Style converters switch this with the model.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("Label", "color:", "styling", false,
                    "\"Set text color symbol or hex string.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "colorValue"),
                M("Label", "alignment:", "layout", false,
                    "\"MAUI HorizontalTextAlignment (#start, #center, #end). Icon chevrons use #center.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol"),
                M("Label", "wrap:", "typography", false,
                    "\"When false, keep the text on one line so the host can shrink-wrap it (MAUI Popup label).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("Label", "underline", "typography", false,
                    "\"MAUI TextDecorations=Underline. Hosts draw a line under the label.\"\n    <primitive: #widgetFlag>\n    ^ self"),
                M("Label", "onTap:", "events", false,
                    "\"Tap block. HyperlinkLabel dispatches #{ #type -> #openUrl. #value -> url }.\"\n    <primitive: #widgetOnTap>\n    ^ self",
                    "aBlock")
            }),

        new(
            Name: "Button",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "text onTap imageSource imageWidth imageHeight tintColor pickMedia onMediaPicked",
            Comment: "Interactive button that invokes an MVU dispatch block on tap/click.",
            IsWidget: true,
            Methods: new[]
            {
                M("Button", "text:", "content", false,
                    "\"Set the button caption text.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aString"),
                M("Button", "imageSource:", "content", false,
                    "\"Optional leading image asset name or URI (MAUI Button.ImageSource).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "assetOrUrl"),
                M("Button", "imageWidth:", "layout", false,
                    "\"Optional ImageSource width (default 48 when imageSource: is set).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "width"),
                M("Button", "imageHeight:", "layout", false,
                    "\"Optional ImageSource height (default 48 when imageSource: is set).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "height"),
                M("Button", "contentLayout:", "layout", false,
                    "\"MAUI Button.ContentLayout position: #top stacks ImageSource above the caption.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "position"),
                M("Button", "contentSpacing:", "layout", false,
                    "\"Gap between Button image and caption (MAUI ContentLayout spacing).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("Button", "minimumWidth:", "sizing", false,
                    "\"MAUI MinimumWidthRequest. The button may grow wider than this.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("Button", "tintColor:", "styling", false,
                    "\"Optional image tint (MAUI IconTintColorBehavior on ImageButton).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Button", "disabledBackgroundColor:", "styling", false,
                    "\"MAUI Button Disabled VisualState Background. Hosts paint this fill when enabled: is false.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Button", "disabledForegroundColor:", "styling", false,
                    "\"MAUI Button Disabled VisualState TextColor. Hosts paint this caption when enabled: is false.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Button", "onTap:", "events", false,
                    "\"Attach a zero-argument block invoked when clicked (e.g. [ dispatch value: #increment ]).\"\n    <primitive: #widgetOnTap>\n    ^ self",
                    "actionBlock"),
                M("Button", "pickMedia:", "behavior", false,
                    "\"#video or #image. A tap opens the platform media picker (MAUI MediaPicker.PickVideosAsync).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aSymbol"),
                M("Button", "onMediaPicked:", "events", false,
                    "\"One-arg block with the picked file path or content URI; not called when the picker is cancelled.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pickedBlock")
            }),

        new(
            Name: "RaisedButton",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "text onTap depth shadowEdges borderColor fontSize",
            Comment: "3D push button: a gradient face lifted on a drop shadow (shadowEdges:, default bottom + right). Held, the face sinks toward the shadow by most of depth: and the shadow nearly disappears; release springs it back, then onTap: runs (HOST_PARITY: RaisedButtonPress).",
            IsWidget: true,
            Methods: new[]
            {
                M("RaisedButton", "text:", "content", false,
                    "\"Set the button caption text.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aString"),
                M("RaisedButton", "onTap:", "events", false,
                    "\"Zero-argument block run after the face springs back up (e.g. [ dispatch value: #increment ]).\"\n    <primitive: #widgetOnTap>\n    ^ self",
                    "actionBlock"),
                M("RaisedButton", "depth:", "styling", false,
                    "\"Lift above the page in points (default 4). The shadow offset is depth; a press sinks the face by 0.75 * depth.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "points"),
                M("RaisedButton", "shadowEdges:", "styling", false,
                    "\"Edges that cast the shadow (default bottom + right): any of #top #bottom #left #right, or #all / #none. Accepts a symbol, string ('top left') or array (#(#top #left)). The face sinks toward the shadow when pressed.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "edges"),
                M("RaisedButton", "nativePress:", "styling", false,
                    "\"true: drive the press with the platform's own button (Avalonia Button :pressed styles + transitions, Compose Material Button pressed elevation + interactionSource, SwiftUI ButtonStyle isPressed). A quick tap may show only part of the press. false (default): hand-tracked press that always plays fully.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("RaisedButton", "borderColor:", "styling", false,
                    "\"Face edge color. Defaults to backgroundColor: darkened.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("RaisedButton", "fontSize:", "typography", false,
                    "\"Caption size in points (default 16).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "points"),
                M("RaisedButton", "bold", "typography", false,
                    "\"Render the caption in bold.\"\n    <primitive: #widgetFlag>\n    ^ self")
            }),

        new(
            Name: "TextField",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "text placeholder onChange isPassword selectAllOnFocus multiline focusKey nextFocusKey onSubmit borderColor borderThickness focusBorderColor focusBackgroundColor focusForegroundColor focusPlaceholderColor",
            Comment: "Single-line editable text input view (multiline: for MAUI Editor).",
            IsWidget: true,
            Methods: new[]
            {
                M("TextField", "text:", "content", false,
                    "\"Set the current text value.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aString"),
                M("TextField", "placeholder:", "content", false,
                    "\"Set hint text shown when empty.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "hintString"),
                M("TextField", "isPassword:", "content", false,
                    "\"When true, mask characters (MAUI Entry.IsPassword).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("TextField", "selectAllOnFocus:", "events", false,
                    "\"When true, select all text on focus (MAUI SelectAllTextBehavior).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("TextField", "multiline:", "content", false,
                    "\"When true, accept returns and wrap (MAUI Editor parity).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("TextField", "focusKey:", "events", false,
                    "\"Stable focus identity for restore / nextFocusKey: targeting.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "keySymbol"),
                M("TextField", "nextFocusKey:", "events", false,
                    "\"On Enter/Return, focus the TextField with this focusKey: (MAUI SetFocusOnEntryCompleted).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "keySymbol"),
                M("TextField", "onSubmit:", "events", false,
                    "\"Zero-arg block on Enter/Return (Entry.Completed).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionBlock"),
                M("TextField", "onChange:", "events", false,
                    "\"Attach a one-argument block called when the text changes.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "changeBlock"),
                M("TextField", "onFocus:", "events", false,
                    "\"Zero-arg block when the Entry receives focus. MAUI Focused / IsFocused property trigger.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionBlock"),
                M("TextField", "onBlur:", "events", false,
                    "\"Zero-arg block when the Entry loses focus. MAUI Unfocused.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionBlock"),
                M("TextField", "borderColor:", "styling", false,
                    "\"Idle/unfocused stroke. Transparent or omitted → MAUI Entry borderless until focus.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "colorOrTransparent"),
                M("TextField", "borderThickness:", "styling", false,
                    "\"Idle stroke width. Defaults to 0 when borderColor: is transparent/omitted.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aNumber"),
                M("TextField", "focusBorderColor:", "styling", false,
                    "\"Focused stroke (FocusBorderEffect). Default #1C1C1E when idle is borderless.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aColor"),
                M("TextField", "focusBackgroundColor:", "styling", false,
                    "\"MAUI Trigger Property=IsFocused BackgroundColor setter. Host paints this fill while focused.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aColor"),
                M("TextField", "focusForegroundColor:", "styling", false,
                    "\"MAUI Trigger Property=IsFocused TextColor setter. Host paints this ink while focused.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aColor"),
                M("TextField", "focusPlaceholderColor:", "styling", false,
                    "\"MAUI Trigger Property=IsFocused PlaceholderColor setter. Host paints this hint while focused.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aColor"),
                M("TextField", "fontFamily:", "typography", false,
                    "\"MAUI FontFamily alias resolved from project Assets/*.ttf.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "familyName"),
                M("TextField", "fontSize:", "typography", false,
                    "\"Text size in points.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "points"),
                M("TextField", "characterSpacing:", "typography", false,
                    "\"MAUI CharacterSpacing in 1/100 em.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "hundredthsOfEm"),
                M("TextField", "placeholderColor:", "styling", false,
                    "\"MAUI PlaceholderColor for the empty hint.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aColor"),
                M("TextField", "searchBar", "content", false,
                    "\"MAUI SearchBar chrome: rounded field, leading magnifier, and trailing Clear (×) when text is present.\"\n    <primitive: #widgetFlag>\n    ^ self")
            }),

        new(
            Name: "Switch",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "isOn text onChange enabled",
            Comment: "Interactive boolean toggle switch (SwiftUI Toggle / Swing JCheckBox / Avalonia ToggleSwitch).",
            IsWidget: true,
            Methods: new[]
            {
                M("Switch", "isOn:", "content", false,
                    "\"Set whether the switch is toggled on (true or false).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("Switch", "text:", "content", false,
                    "\"Set an optional label caption displayed alongside the switch.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aString"),
                M("Switch", "onChange:", "events", false,
                    "\"Attach a one-argument block called with the new boolean value when toggled.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "changeBlock"),
                M("Switch", "enabled:", "layout", false,
                    "\"MAUI IsEnabled — false greys out the toggle (no user interaction).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean")
            }),

        new(
            Name: "Hamburger",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "color onTap",
            Comment: "MAUI Shell flyout icon — three equal bars, no disc. color: is the bar color. onTap: opens the menu.",
            IsWidget: true,
            Methods: new[]
            {
                M("Hamburger", "color:", "styling", false,
                    "\"Bar color. AppThemeBinding Light/Dark follows the page theme.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Hamburger", "onTap:", "events", false,
                    "\"Block invoked when the icon is tapped.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionBlock"),
                M("Hamburger", "alignment:", "layout", false,
                    "\"Horizontal placement in an Overlay (start is the shell leading edge).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignment"),
                M("Hamburger", "verticalAlignment:", "layout", false,
                    "\"Vertical placement in an Overlay.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignment")
            }),

        new(
            Name: "CheckBox",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "isChecked text onChange",
            Comment: "MAUI CheckBox parity — boolean box toggle (Avalonia CheckBox).",
            IsWidget: true,
            Methods: new[]
            {
                M("CheckBox", "isChecked:", "content", false,
                    "\"Set whether the box is checked (true or false).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("CheckBox", "isOn:", "content", false,
                    "\"Alias of isChecked: for Switch-like call sites.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("CheckBox", "text:", "content", false,
                    "\"Optional caption beside the box.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aString"),
                M("CheckBox", "onChange:", "events", false,
                    "\"One-arg block with the new boolean when toggled.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "changeBlock")
            }),

        new(
            Name: "RadioButton",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "isChecked text group onChange",
            Comment: "MAUI RadioButton — exclusive choice in a group: (Avalonia RadioButton).",
            IsWidget: true,
            Methods: new[]
            {
                M("RadioButton", "isChecked:", "content", false,
                    "\"Set whether this radio is selected (true or false).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("RadioButton", "text:", "content", false,
                    "\"Caption beside the radio circle (MAUI Content).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aString"),
                M("RadioButton", "group:", "content", false,
                    "\"Mutual-exclusion group name (MAUI GroupName).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "groupName"),
                M("RadioButton", "onChange:", "events", false,
                    "\"One-arg block with the new boolean when selection changes.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "changeBlock")
            }),

        new(
            Name: "Image",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "source pressedSource aspect aspectFit tintColor onTap",
            Comment: "Displays a local asset or remote image. tintColor: mirrors MAUI IconTintColorBehavior; pressedSource: mirrors ImageTouchBehavior.",
            IsWidget: true,
            Methods: new[]
            {
                M("Image", "source:", "content", false,
                    "\"Set asset name or URI of the image.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "assetOrUrl"),
                M("Image", "pressedSource:", "content", false,
                    "\"Optional image shown while pressed (MAUI ImageTouchBehavior.PressedImageSource).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "assetOrUrl"),
                M("Image", "tintColor:", "styling", false,
                    "\"Optional solid tint (MAUI IconTintColorBehavior). Empty/nil keeps original colors.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Image", "onTap:", "events", false,
                    "\"Optional tap handler (ImageButton parity).\"\n    <primitive: #widgetOnTap>\n    ^ self",
                    "actionBlock"),
                M("Image", "aspect:", "layout", false,
                    "\"MAUI Aspect. #fill crops to the bounds (AspectFill). #fit letterboxes (AspectFit).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "fitOrFill"),
                M("Image", "aspectFit", "layout", false,
                    "\"Scale the image uniformly to fit within its bounds.\"\n    <primitive: #widgetFlag>\n    ^ self"),
                M("Image", "rotation:", "styling", false,
                    "\"MAUI Rotation in degrees (clockwise).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "degrees"),
                M("Image", "rotateCycle:", "animation", false,
                    "\"Host-local headings in degrees. The control steps through them without an MVU rebuild.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "degrees"),
                M("Image", "rotateEvery:", "animation", false,
                    "\"Milliseconds between rotateCycle: steps. Default 300.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "milliseconds")
            }),

        new(
            Name: "WebView",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "source",
            Comment: "MAUI WebView. Live (macOS WKWebView), Swift, and Android load source: as URL or HTML.",
            IsWidget: true,
            Methods: new[]
            {
                M("WebView", "source:", "content", false,
                    "\"URL or HTML source loaded by the host web view.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "urlOrHtml")
            }),

        new(
            Name: "Video",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "source autoPlay transportControls isLooping playState seekTo videoKey onStatusChanged onPositionChanged onDurationChanged",
            Comment: "MAUI Video (CreateHandlerDemo). Hosts reuse the platform player: AVPlayerView (Live macOS), AVPlayerViewController (iOS), VideoView + MediaController (Android).",
            IsWidget: true,
            Methods: new[]
            {
                M("Video", "source:", "content", false,
                    "\"URL, absolute file path, or a bundled asset name (Assets/AppleVideo.mp4).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "urlOrPath"),
                M("Video", "autoPlay:", "behavior", false,
                    "\"MAUI AutoPlay. Default true: start as soon as the source is ready.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("Video", "transportControls:", "behavior", false,
                    "\"MAUI AreTransportControlsEnabled. Default true: the platform player shows its own controls.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("Video", "isLooping:", "behavior", false,
                    "\"MAUI IsLooping. Rewind and play again at the end.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("Video", "playState:", "behavior", false,
                    "\"#play, #pause, or #stop. MAUI Video.Play / Pause / Stop as model state for custom transport buttons.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aSymbol"),
                M("Video", "seekTo:", "behavior", false,
                    "\"Seconds. The host seeks when the value changes; negative is ignored (MAUI PositionSlider sets Position).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "seconds"),
                M("Video", "videoKey:", "behavior", false,
                    "\"Keeps the same platform player across re-renders when the source alone is not unique.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aSymbol"),
                M("Video", "onStatusChanged:", "events", false,
                    "\"One-arg block with MAUI VideoStatus: #notReady, #playing, or #paused.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "statusBlock"),
                M("Video", "onPositionChanged:", "events", false,
                    "\"One-arg block with the playback position in whole seconds (MAUI Video.Position).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "positionBlock"),
                M("Video", "onDurationChanged:", "events", false,
                    "\"One-arg block with the clip duration in whole seconds once it is known (MAUI Video.Duration).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "durationBlock")
            }),

        new(
            Name: "TabBar",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "items selectedItem onSelect selectedColor unselectedColor",
            Comment: "MAUI TabbedPage tab bar — bottom dock; host slides the selection pill (HOST_PARITY: TabBarSelectionSlide).",
            IsWidget: true,
            Methods: new[]
            {
                M("TabBar", "items:", "content", false,
                    "\"List of tab dicts (#name) or strings.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "tabItems"),
                M("TabBar", "selectedItem:", "content", false,
                    "\"Selected tab name (string) or index.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "nameOrIndex"),
                M("TabBar", "onSelect:", "events", false,
                    "\"Block [ :item | … ] when a tab is tapped.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "actionBlock"),
                M("TabBar", "selectedColor:", "appearance", false,
                    "\"Selected icon/label color (MAUI SelectedTabColor).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("TabBar", "unselectedColor:", "appearance", false,
                    "\"Unselected icon/label color (MAUI UnselectedTabColor).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color")
            }),

        new(
            Name: "ImageButton",
            SuperclassName: "Image",
            PackageName: UiPackage,
            InstanceVariableNames: "",
            Comment: "MAUI ImageButton — image-only tap target (same props as Image: source:/width:/height:/onTap:).",
            IsWidget: true,
            Methods: new[]
            {
                M("ImageButton", "source:", "content", false,
                    "\"Set asset name or URI of the image.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "assetOrUrl"),
                M("ImageButton", "onTap:", "events", false,
                    "\"Tap handler.\"\n    <primitive: #widgetOnTap>\n    ^ self",
                    "actionBlock")
            }),

        new(
            Name: "DrawingView",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "width height lineColor lineWidth multiLine clearOnFinish clearEpoch seedNonce previewNonce previewMode drawingKey backgroundColor backgroundBrushStart backgroundBrushEnd onLineStarted onLineCompleted onLineCancelled onPoint",
            Comment: "MAUI CommunityToolkit DrawingView — ink canvas (also accepted as CanvasView). Survives Live MVU rebuilds via drawingKey:.",
            IsWidget: true,
            Methods: new[]
            {
                M("DrawingView", "width:", "sizing", false,
                    "\"Canvas width.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels"),
                M("DrawingView", "height:", "sizing", false,
                    "\"Canvas height.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels"),
                M("DrawingView", "lineColor:", "styling", false,
                    "\"Stroke color.\"\n    <primitive: #widgetProp>\n    ^ self", "color"),
                M("DrawingView", "lineWidth:", "styling", false,
                    "\"Stroke thickness.\"\n    <primitive: #widgetProp>\n    ^ self", "points"),
                M("DrawingView", "multiLine:", "behavior", false,
                    "\"Keep previous strokes (MAUI IsMultiLineModeEnabled).\"\n    <primitive: #widgetProp>\n    ^ self", "flag"),
                M("DrawingView", "clearOnFinish:", "behavior", false,
                    "\"Clear canvas after each completed stroke.\"\n    <primitive: #widgetProp>\n    ^ self", "flag"),
                M("DrawingView", "clearEpoch:", "behavior", false,
                    "\"Bump to clear all strokes (Clear all lines).\"\n    <primitive: #widgetProp>\n    ^ self", "n"),
                M("DrawingView", "seedNonce:", "behavior", false,
                    "\"Bump to append a seeded sample stroke (Add new line).\"\n    <primitive: #widgetProp>\n    ^ self", "n"),
                M("DrawingView", "previewNonce:", "behavior", false,
                    "\"Bump to refresh DrawingPreview (snapshot or random).\"\n    <primitive: #widgetProp>\n    ^ self", "n"),
                M("DrawingView", "previewMode:", "behavior", false,
                    "\"#snapshot (canvas) or #random (GestureImage random lines).\"\n    <primitive: #widgetProp>\n    ^ self", "mode"),
                M("DrawingView", "drawingKey:", "identity", false,
                    "\"Stable key so Live keeps the canvas across MVU rebuilds.\"\n    <primitive: #widgetProp>\n    ^ self", "key"),
                M("DrawingView", "backgroundColor:", "styling", false,
                    "\"Solid canvas fill.\"\n    <primitive: #widgetProp>\n    ^ self", "color"),
                M("DrawingView", "backgroundBrushStart:", "styling", false,
                    "\"Gradient fill start.\"\n    <primitive: #widgetProp>\n    ^ self", "color"),
                M("DrawingView", "backgroundBrushEnd:", "styling", false,
                    "\"Gradient fill end.\"\n    <primitive: #widgetProp>\n    ^ self", "color"),
                M("DrawingView", "onLineStarted:", "events", false,
                    "\"Zero-arg block when a stroke begins.\"\n    <primitive: #widgetProp>\n    ^ self", "actionBlock"),
                M("DrawingView", "onLineCompleted:", "events", false,
                    "\"One-arg block with point count when a stroke ends.\"\n    <primitive: #widgetProp>\n    ^ self", "actionBlock"),
                M("DrawingView", "onLineCancelled:", "events", false,
                    "\"Zero-arg block when capture is lost mid-stroke.\"\n    <primitive: #widgetProp>\n    ^ self", "actionBlock"),
                M("DrawingView", "onPoint:", "events", false,
                    "\"Two-arg block x:y for the first point of a stroke.\"\n    <primitive: #widgetProp>\n    ^ self", "actionBlock")
            }),

        new(
            Name: "DrawingPreview",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "drawingKey previewKey width height backgroundColor",
            Comment: "MAUI DrawingViewPage GestureImage — shows snapshot/random render for a DrawingView drawingKey:.",
            IsWidget: true,
            Methods: new[]
            {
                M("DrawingPreview", "drawingKey:", "identity", false,
                    "\"Same key as the paired DrawingView.\"\n    <primitive: #widgetProp>\n    ^ self", "key"),
                M("DrawingPreview", "previewKey:", "identity", false,
                    "\"Alias of drawingKey:.\"\n    <primitive: #widgetProp>\n    ^ self", "key"),
                M("DrawingPreview", "width:", "sizing", false,
                    "\"Preview width.\"\n    <primitive: #widgetProp>\n    ^ self", "n"),
                M("DrawingPreview", "height:", "sizing", false,
                    "\"Preview height.\"\n    <primitive: #widgetProp>\n    ^ self", "n"),
                M("DrawingPreview", "backgroundColor:", "styling", false,
                    "\"Empty preview fill (MAUI gray GestureImage).\"\n    <primitive: #widgetProp>\n    ^ self", "color")
            }),

        new(
            Name: "GraphicsView",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "width height drawable",
            Comment: "MAUI GraphicsView — canvas drawable (HOST_PARITY: GraphicsViewAnalogClock for #clock).",
            IsWidget: true,
            Methods: new[]
            {
                M("GraphicsView", "width:", "sizing", false,
                    "\"Canvas width.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels"),
                M("GraphicsView", "height:", "sizing", false,
                    "\"Canvas height.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels"),
                M("GraphicsView", "drawable:", "content", false,
                    "\"#clock draws the ControlGallery GraphicsDrawable analog clock (live time).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "drawableKind"),
                M("GraphicsView", "alignment:", "layout", false,
                    "\"#center / #leading / #trailing.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol")
            }),

        new(
            Name: "Ellipse",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "width height fill stroke strokeThickness",
            Comment: "MAUI Ellipse — oval/circle with fill: and/or stroke: (HOST_PARITY: EllipseShape).",
            IsWidget: true,
            Methods: new[]
            {
                M("Ellipse", "width:", "sizing", false,
                    "\"Bounds width.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels"),
                M("Ellipse", "height:", "sizing", false,
                    "\"Bounds height.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels"),
                M("Ellipse", "fill:", "styling", false,
                    "\"Interior brush (MAUI Ellipse.Fill). Omit for stroke-only.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Ellipse", "stroke:", "styling", false,
                    "\"Outline color (MAUI Ellipse.Stroke).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Ellipse", "strokeThickness:", "styling", false,
                    "\"Outline width (MAUI StrokeThickness).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "points"),
                M("Ellipse", "alignment:", "layout", false,
                    "\"#center / #leading / #trailing.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol")
            }),

        new(
            Name: "Line",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "x1 y1 x2 y2 stroke strokeThickness strokeLineCap",
            Comment: "MAUI Shapes Line — segment between (x1,y1) and (x2,y2) (HOST_PARITY: LineShape).",
            IsWidget: true,
            Methods: new[]
            {
                M("Line", "x1:", "geometry", false,
                    "\"Start X (MAUI Line.X1).\"\n    <primitive: #widgetProp>\n    ^ self", "points"),
                M("Line", "y1:", "geometry", false,
                    "\"Start Y (MAUI Line.Y1).\"\n    <primitive: #widgetProp>\n    ^ self", "points"),
                M("Line", "x2:", "geometry", false,
                    "\"End X (MAUI Line.X2).\"\n    <primitive: #widgetProp>\n    ^ self", "points"),
                M("Line", "y2:", "geometry", false,
                    "\"End Y (MAUI Line.Y2).\"\n    <primitive: #widgetProp>\n    ^ self", "points"),
                M("Line", "stroke:", "styling", false,
                    "\"Stroke color (MAUI Line.Stroke).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Line", "strokeThickness:", "styling", false,
                    "\"Stroke width (MAUI StrokeThickness).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "points"),
                M("Line", "strokeLineCap:", "styling", false,
                    "\"#round / #flat / #square (MAUI StrokeLineCap).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "capSymbol"),
                M("Line", "alignment:", "layout", false,
                    "\"#center / #leading / #trailing.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol"),
                M("Line", "verticalAlignment:", "layout", false,
                    "\"#center / #top / #bottom.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol")
            }),

        new(
            Name: "Polygon",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "points fill stroke strokeThickness",
            Comment: "MAUI Shapes Polygon — closed fill from point list (HOST_PARITY: PolygonShape).",
            IsWidget: true,
            Methods: new[]
            {
                M("Polygon", "points:", "geometry", false,
                    "\"MAUI PointCollection string (e.g. '0 48, 0 144, 96 150, …').\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pointList"),
                M("Polygon", "fill:", "styling", false,
                    "\"Interior brush (MAUI Polygon.Fill).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Polygon", "stroke:", "styling", false,
                    "\"Outline color (MAUI Polygon.Stroke).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Polygon", "strokeThickness:", "styling", false,
                    "\"Outline width (MAUI StrokeThickness).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "points"),
                M("Polygon", "alignment:", "layout", false,
                    "\"#center / #leading / #trailing.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol"),
                M("Polygon", "verticalAlignment:", "layout", false,
                    "\"#center / #top / #bottom.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol")
            }),

        new(
            Name: "Polyline",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "points stroke strokeThickness strokeLineJoin aspect",
            Comment: "MAUI Shapes Polyline — open stroke from point list (HOST_PARITY: PolylineShape).",
            IsWidget: true,
            Methods: new[]
            {
                M("Polyline", "points:", "geometry", false,
                    "\"MAUI PointCollection string (e.g. '0,0 10,30 15,0 …').\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pointList"),
                M("Polyline", "stroke:", "styling", false,
                    "\"Stroke color (MAUI Polyline.Stroke).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Polyline", "strokeThickness:", "styling", false,
                    "\"Stroke width (MAUI StrokeThickness).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "points"),
                M("Polyline", "strokeLineJoin:", "styling", false,
                    "\"#round / #bevel / #miter (MAUI StrokeLineJoin).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "joinSymbol"),
                M("Polyline", "aspect:", "geometry", false,
                    "\"#uniform / #fill / #none (MAUI Aspect).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aspectSymbol"),
                M("Polyline", "alignment:", "layout", false,
                    "\"#center / #leading / #trailing.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol"),
                M("Polyline", "verticalAlignment:", "layout", false,
                    "\"#center / #top / #bottom.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "alignSymbol")
            }),

        new(
            Name: "Path",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "data fill stroke strokeThickness width height",
            Comment: "MAUI Shapes Path — SVG-ish path data. fill: paints a torn edge; stroke: paints a curve.",
            IsWidget: true,
            Methods: new[]
            {
                M("Path", "data:", "content", false,
                    "\"Path markup (M/L/C…).\"\n    <primitive: #widgetProp>\n    ^ self", "pathData"),
                M("Path", "fill:", "styling", false,
                    "\"Fill color. A filled path with no width stretches across the parent (torn check edge).\"\n    <primitive: #widgetProp>\n    ^ self", "color"),
                M("Path", "stroke:", "styling", false,
                    "\"Stroke color.\"\n    <primitive: #widgetProp>\n    ^ self", "color"),
                M("Path", "strokeThickness:", "styling", false,
                    "\"Stroke width.\"\n    <primitive: #widgetProp>\n    ^ self", "points"),
                M("Path", "width:", "sizing", false,
                    "\"Preferred width.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels"),
                M("Path", "height:", "sizing", false,
                    "\"Preferred height.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels")
            }),

        new(
            Name: "DoughnutChart",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "slices width height",
            Comment: "MAUI SfCircularChart doughnut. slices: is a list of #{ #title #value #color }. Arcs start at 3 o'clock and run clockwise; labels sit outside the ring.",
            IsWidget: true,
            Methods: new[]
            {
                M("DoughnutChart", "slices:", "content", false,
                    "\"Slice dicts: #title, #value (or #count), #color.\"\n    <primitive: #widgetProp>\n    ^ self", "sliceList"),
                M("DoughnutChart", "width:", "sizing", false,
                    "\"Chart width, including outside labels.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels"),
                M("DoughnutChart", "height:", "sizing", false,
                    "\"Chart height.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels")
            }),

        new(
            Name: "RadialGaugeChart",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "minimum maximum current desired unit",
            Comment: "Microcharts TemperatureChart semicircle. Upper arc from minimum to maximum, with current and desired captions.",
            IsWidget: true,
            Methods: new[]
            {
                M("RadialGaugeChart", "minimum:", "content", false,
                    "\"Gauge minimum (left caption).\"\n    <primitive: #widgetProp>\n    ^ self", "aNumber"),
                M("RadialGaugeChart", "maximum:", "content", false,
                    "\"Gauge maximum (right caption).\"\n    <primitive: #widgetProp>\n    ^ self", "aNumber"),
                M("RadialGaugeChart", "current:", "content", false,
                    "\"Current sensor value.\"\n    <primitive: #widgetProp>\n    ^ self", "aNumber"),
                M("RadialGaugeChart", "desired:", "content", false,
                    "\"Desired sensor value.\"\n    <primitive: #widgetProp>\n    ^ self", "aNumber"),
                M("RadialGaugeChart", "unit:", "content", false,
                    "\"Caption suffix, typically °.\"\n    <primitive: #widgetProp>\n    ^ self", "text")
            }),

        new(
            Name: "BarGaugeChart",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "minimum maximum current unit",
            Comment: "Microcharts LightChart horizontal bar. Track plus current fill and a percent caption.",
            IsWidget: true,
            Methods: new[]
            {
                M("BarGaugeChart", "minimum:", "content", false,
                    "\"Bar minimum.\"\n    <primitive: #widgetProp>\n    ^ self", "aNumber"),
                M("BarGaugeChart", "maximum:", "content", false,
                    "\"Bar maximum.\"\n    <primitive: #widgetProp>\n    ^ self", "aNumber"),
                M("BarGaugeChart", "current:", "content", false,
                    "\"Current sensor value.\"\n    <primitive: #widgetProp>\n    ^ self", "aNumber"),
                M("BarGaugeChart", "unit:", "content", false,
                    "\"Caption suffix, typically %.\"\n    <primitive: #widgetProp>\n    ^ self", "text")
            }),

        new(
            Name: "EasingCard",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "title easing pathData pathStroke width height cornerRadius backgroundColor borderColor strokeThickness onDoubleTap",
            Comment: "MAUI Animations sample EasingCard — curve Path, tap axis/box preview with easing, double-tap opens editor.",
            IsWidget: true,
            Methods: new[]
            {
                M("EasingCard", "title:", "content", false,
                    "\"Card title (easing name).\"\n    <primitive: #widgetProp>\n    ^ self", "text"),
                M("EasingCard", "easing:", "animation", false,
                    "\"Easing key for box TranslateTo (BounceIn, CubicOut, …).\"\n    <primitive: #widgetProp>\n    ^ self", "name"),
                M("EasingCard", "pathData:", "content", false,
                    "\"Curve Path.Data.\"\n    <primitive: #widgetProp>\n    ^ self", "pathData"),
                M("EasingCard", "pathStroke:", "styling", false,
                    "\"Curve stroke color.\"\n    <primitive: #widgetProp>\n    ^ self", "color"),
                M("EasingCard", "onDoubleTap:", "events", false,
                    "\"Open easing editor (MAUI Navigation.PushAsync).\"\n    <primitive: #widgetProp>\n    ^ self", "actionBlock"),
                M("EasingCard", "width:", "sizing", false,
                    "\"Card width.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels"),
                M("EasingCard", "height:", "sizing", false,
                    "\"Card height.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels")
            }),

        new(
            Name: "EasingTrack",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "easing durationMs rateMs isPlaying isLooping playEpoch resetEpoch onDone height",
            Comment: "MAUI EasingEditorPage AnimationTrack — pink tile translates with easing; playEpoch/resetEpoch drive host chrome.",
            IsWidget: true,
            Methods: new[]
            {
                M("EasingTrack", "easing:", "animation", false,
                    "\"Easing name.\"\n    <primitive: #widgetProp>\n    ^ self", "name"),
                M("EasingTrack", "durationMs:", "animation", false,
                    "\"Tween duration.\"\n    <primitive: #widgetProp>\n    ^ self", "ms"),
                M("EasingTrack", "rateMs:", "animation", false,
                    "\"Frame rate (ms).\"\n    <primitive: #widgetProp>\n    ^ self", "ms"),
                M("EasingTrack", "isPlaying:", "animation", false,
                    "\"True while tweening.\"\n    <primitive: #widgetProp>\n    ^ self", "flag"),
                M("EasingTrack", "isLooping:", "animation", false,
                    "\"Repeat when done.\"\n    <primitive: #widgetProp>\n    ^ self", "flag"),
                M("EasingTrack", "playEpoch:", "animation", false,
                    "\"Bump to start tween.\"\n    <primitive: #widgetProp>\n    ^ self", "n"),
                M("EasingTrack", "resetEpoch:", "animation", false,
                    "\"Bump to reset tile/pacer.\"\n    <primitive: #widgetProp>\n    ^ self", "n"),
                M("EasingTrack", "onDone:", "events", false,
                    "\"Fired when a non-looping tween finishes.\"\n    <primitive: #widgetProp>\n    ^ self", "actionBlock"),
                M("EasingTrack", "height:", "sizing", false,
                    "\"Track height.\"\n    <primitive: #widgetProp>\n    ^ self", "pixels")
            }),

        new(
            Name: "AvatarView",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "source text textColor backgroundColor backgroundBrushStart backgroundBrushEnd cornerRadius borderWidth borderColor borderBrushStart borderBrushEnd fontSize bold italic padding strokeShape clipWidth shadowColor shadowOpacity shadowRadius shadowOffset rotation",
            Comment: "MAUI CommunityToolkit AvatarView — image or initials text with solid/gradient stroke and fill; optional polyline StrokeShape clip and drop shadow.",
            IsWidget: true,
            Methods: new[]
            {
                M("AvatarView", "source:", "content", false,
                    "\"Image URI / asset / Gravatar URL (preferred over text when set).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "assetOrUrl"),
                M("AvatarView", "imageSource:", "content", false,
                    "\"Alias of source:.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "assetOrUrl"),
                M("AvatarView", "text:", "content", false,
                    "\"Initials or label when ImageSource is empty.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "label"),
                M("AvatarView", "textColor:", "styling", false,
                    "\"Foreground for text mode.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("AvatarView", "backgroundColor:", "styling", false,
                    "\"Solid fill behind image/text.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("AvatarView", "backgroundBrushStart:", "styling", false,
                    "\"Gradient fill start (with backgroundBrushEnd:; AvatarViewColors Gold→Red).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("AvatarView", "backgroundBrushEnd:", "styling", false,
                    "\"Gradient fill end.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("AvatarView", "cornerRadius:", "styling", false,
                    "\"Uniform number or MAUI 'tl,tr,br,bl' string.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "radius"),
                M("AvatarView", "borderWidth:", "styling", false,
                    "\"Stroke thickness (0 hides solid border).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "width"),
                M("AvatarView", "borderColor:", "styling", false,
                    "\"Solid stroke color.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("AvatarView", "borderBrushStart:", "styling", false,
                    "\"Gradient stroke start (with borderBrushEnd:).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("AvatarView", "borderBrushEnd:", "styling", false,
                    "\"Gradient stroke end.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("AvatarView", "fontSize:", "styling", false,
                    "\"Text mode font size.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "points"),
                M("AvatarView", "bold:", "styling", false,
                    "\"Text mode bold.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "flag"),
                M("AvatarView", "italic:", "styling", false,
                    "\"Text mode italic.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "flag"),
                M("AvatarView", "padding:", "styling", false,
                    "\"Inner content padding.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "points"),
                M("AvatarView", "strokeShape:", "styling", false,
                    "\"MAUI StrokeShape polyline string (e.g. 'Polyline 24,0 29,16 …') — clips avatar to that polygon.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "polylineSpec"),
                M("AvatarView", "clipWidth:", "styling", false,
                    "\"Show only the left clipWidth pixels (MAUI RectangleGeometry half-star).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("AvatarView", "shadowColor:", "styling", false,
                    "\"MAUI Shadow.Brush color.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("AvatarView", "shadowOpacity:", "styling", false,
                    "\"MAUI Shadow.Opacity (0..1).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "amount"),
                M("AvatarView", "shadowRadius:", "styling", false,
                    "\"MAUI Shadow.Radius (blur).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "blur"),
                M("AvatarView", "shadowOffset:", "styling", false,
                    "\"MAUI Shadow.Offset as 'x,y'.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "xy"),
                M("AvatarView", "rotation:", "styling", false,
                    "\"Degrees of RenderTransform rotation (MAUI Rotation).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "degrees")
            }),

        new(
            Name: "DatePicker",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "value format onChange",
            Comment: "Calendar date picker (MAUI DatePicker). value: is yyyy-MM-dd; format: is e.g. 'D' or 'd'; onChange: receives yyyy-MM-dd.",
            IsWidget: true,
            Methods: new[]
            {
                M("DatePicker", "value:", "content", false,
                    "\"Selected date as yyyy-MM-dd (or empty).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "dateString"),
                M("DatePicker", "format:", "style", false,
                    "\"Display date format (e.g. 'D' for long date, 'd' for short date).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "formatString"),
                M("DatePicker", "onChange:", "events", false,
                    "\"One-arg block invoked with the selected yyyy-MM-dd string.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "changeBlock")
            }),

        new(
            Name: "TimePicker",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "value format onChange",
            Comment: "Native time picker (MAUI TimePicker). value: is a time string (e.g. '9:00:00 AM' or '09:00'); format: is e.g. 'T' or 't'; onChange: receives the updated time string.",
            IsWidget: true,
            Methods: new[]
            {
                M("TimePicker", "value:", "content", false,
                    "\"Selected time string (e.g. '9:00:00 AM' or '09:00').\"\n    <primitive: #widgetProp>\n    ^ self",
                    "timeString"),
                M("TimePicker", "format:", "style", false,
                    "\"Display time format (e.g. 'T' for long time, 't' for short time).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "formatString"),
                M("TimePicker", "onChange:", "events", false,
                    "\"One-arg block invoked with the selected time string.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "changeBlock")
            }),

        new(
            Name: "Slider",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "value min max onChange foregroundColor backgroundColor sliderKey",
            Comment: "Continuous value picker (MAUI Slider). value:/min:/max: with onChange:.",
            IsWidget: true,
            Methods: new[]
            {
                M("Slider", "value:", "content", false,
                    "\"Current slider position (typically between min: and max:).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aNumber"),
                M("Slider", "min:", "content", false,
                    "\"Minimum value (MAUI Slider.Minimum).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aNumber"),
                M("Slider", "max:", "content", false,
                    "\"Maximum value (MAUI Slider.Maximum).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aNumber"),
                M("Slider", "sliderKey:", "content", false,
                    "\"Stable key so Live keeps the same Avalonia Slider across MVU rebuilds while dragging.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aSymbol"),
                M("Slider", "onChange:", "events", false,
                    "\"One-arg block invoked with the new numeric value while dragging.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "changeBlock"),
                M("Slider", "foregroundColor:", "styling", false,
                    "\"Track/thumb accent (MAUI MinimumTrackColor / ThumbColor).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Slider", "backgroundColor:", "styling", false,
                    "\"Unfilled track (MAUI MaximumTrackColor).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color")
            }),

        new(
            Name: "Stepper",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "value min max increment onChange",
            Comment: "Discrete − / + value control (MAUI Stepper).",
            IsWidget: true,
            Methods: new[]
            {
                M("Stepper", "value:", "content", false,
                    "\"Current stepper value.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aNumber"),
                M("Stepper", "min:", "content", false,
                    "\"Minimum value (MAUI Stepper.Minimum).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aNumber"),
                M("Stepper", "max:", "content", false,
                    "\"Maximum value (MAUI Stepper.Maximum).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aNumber"),
                M("Stepper", "increment:", "content", false,
                    "\"Step size (MAUI Stepper.Increment).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aNumber"),
                M("Stepper", "onChange:", "events", false,
                    "\"One-arg block invoked with the new numeric value.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "changeBlock")
            }),

        new(
            Name: "CameraView",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "isPreviewing cameraName captureSeq height width",
            Comment: "Live camera preview (MAUI CameraView). Live Mac host uses AVFoundation via FlashCap.",
            IsWidget: true,
            Methods: new[]
            {
                M("CameraView", "isPreviewing:", "content", false,
                    "\"true starts the device preview; false stops it.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("CameraView", "cameraName:", "content", false,
                    "\"Optional display name; host fills FaceTime / device name when empty.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aString"),
                M("CameraView", "captureSeq:", "content", false,
                    "\"Increment to take a JPEG snapshot of the latest frame.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "anInteger"),
                M("CameraView", "height:", "sizing", false,
                    "\"Preview height in logical pixels.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("CameraView", "width:", "sizing", false,
                    "\"Preview width in logical pixels (optional; defaults to stretch).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels")
            }),

        new(
            Name: "ProgressBar",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "progress value min max height foregroundColor",
            Comment: "Determinate progress track (MAUI ProgressBar). progress:/value: in [min:, max:] (default 0..1).",
            IsWidget: true,
            Methods: new[]
            {
                M("ProgressBar", "progress:", "content", false,
                    "\"Filled amount (MAUI ProgressBar.Progress), typically 0.0–1.0.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aNumber"),
                M("ProgressBar", "value:", "content", false,
                    "\"Alias for progress: (same numeric fill).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aNumber"),
                M("ProgressBar", "min:", "content", false,
                    "\"Minimum of the progress range (default 0).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aNumber"),
                M("ProgressBar", "max:", "content", false,
                    "\"Maximum of the progress range (default 1).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aNumber"),
                M("ProgressBar", "height:", "sizing", false,
                    "\"Bar thickness in logical pixels.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "pixels"),
                M("ProgressBar", "foregroundColor:", "styling", false,
                    "\"Fill color (MAUI ProgressColor).\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color")
            }),

        new(
            Name: "Spinner",
            SuperclassName: "View",
            PackageName: UiPackage,
            InstanceVariableNames: "isRunning foregroundColor color",
            Comment: "Indeterminate busy spinner. isRunning: shows/hides the animation.",
            IsWidget: true,
            Methods: new[]
            {
                M("Spinner", "isRunning:", "content", false,
                    "\"When true, show the indeterminate busy animation.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "aBoolean"),
                M("Spinner", "foregroundColor:", "styling", false,
                    "\"Spinner accent color.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color"),
                M("Spinner", "color:", "styling", false,
                    "\"Alias for foregroundColor:.\"\n    <primitive: #widgetProp>\n    ^ self",
                    "color")
            }),

        new(
            Name: "ActivityIndicator",
            SuperclassName: "Spinner",
            PackageName: UiPackage,
            InstanceVariableNames: "",
            Comment: "MAUI ActivityIndicator — TalkDSL kind of Spinner (same isRunning:/foregroundColor:).",
            IsWidget: true,
            Methods: Array.Empty<MethodNode>()),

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
