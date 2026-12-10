using System.Text.Json;
using System.Text.Json.Nodes;

namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Remigrate scaffold for MAUI age verification.
/// Android keeps Play Age Signals. iOS gets Declared Age Range. Windows gets User age consent.
/// Live stays on the shared fake VERIFIED result.
/// </summary>
public static class AgeSignalsPlatformScaffold
{
    public static bool Applies(MauiProjectInfo project)
    {
        if (project.Diagnostics.Any(d =>
                d.Subject.Contains("Xamarin.Google.Android.Play.Age.Signals", StringComparison.Ordinal)))
            return true;

        if (project.PlatformFiles.Any(f =>
                f.Contains("AgeSignalService", StringComparison.OrdinalIgnoreCase)))
            return true;

        if (string.IsNullOrEmpty(project.RootDirectory) || !Directory.Exists(project.RootDirectory))
            return false;

        return Directory.EnumerateFiles(project.RootDirectory, "AgeSignalService.*.cs", SearchOption.AllDirectories)
            .Any(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                      && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
    }

    public static void Apply(MauiProjectInfo project, string outputDir, MauiMigrationResult result)
    {
        if (!Applies(project))
            return;

        Write(outputDir, result, Path.Combine("Shared", "AgeSignalsNative.st"), SharedNative, overwrite: false);
        Write(outputDir, result, Path.Combine("Platforms", "Android", "AgeSignalsNative.android.st"), AndroidNative, overwrite: false);
        Write(outputDir, result, Path.Combine("Platforms", "iOS", "AgeSignalsNative.ios.st"), IosNative, overwrite: true);
        Write(outputDir, result, Path.Combine("Platforms", "Windows", "AgeSignalsNative.win.st"), WindowsNative, overwrite: true);
        Write(outputDir, result, Path.Combine("Platforms", "iOS", "AgeSignalsAppleBridge.swift"), AppleBridgeSwift, overwrite: true);
        Write(outputDir, result, Path.Combine("Platforms", "Windows", "AgeSignalsWindowsBridge.cs"), WindowsBridgeCs, overwrite: true);
        Write(outputDir, result, Path.Combine("Platforms", "Windows", "AgeSignalsMauiServiceAdapter.cs"), MauiServiceAdapterCs, overwrite: true);
        MergeInterop(outputDir, result);
    }

    private static void Write(string outputDir, MauiMigrationResult result, string relative, string contents, bool overwrite)
    {
        var path = Path.Combine(outputDir, relative);
        if (!overwrite && File.Exists(path))
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
        if (!result.GeneratedFiles.Contains(path))
            result.GeneratedFiles.Add(path);
    }

    private static void MergeInterop(string outputDir, MauiMigrationResult result)
    {
        var path = Path.Combine(outputDir, "talkdsl.interop.json");
        JsonObject root;
        if (File.Exists(path))
        {
            root = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject();
        }
        else
        {
            root = new JsonObject { ["libraries"] = new JsonArray() };
        }

        root["libraries"] ??= new JsonArray();
        var mappings = root["mappings"] as JsonArray ?? new JsonArray();
        root["mappings"] = mappings;

        foreach (var mapping in JsonNode.Parse(MappingsJson)!.AsArray())
        {
            var receiver = mapping?["receiverType"]?.GetValue<string>();
            var selector = mapping?["selector"]?.GetValue<string>();
            var existing = mappings.FirstOrDefault(m =>
                m?["receiverType"]?.GetValue<string>() == receiver &&
                m?["selector"]?.GetValue<string>() == selector);
            if (existing is not null)
                mappings.Remove(existing);
            mappings.Add(mapping!.DeepClone());
        }

        File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        if (!result.GeneratedFiles.Contains(path))
            result.GeneratedFiles.Add(path);
    }

    private const string SharedNative =
        """
        "Live / desktop fake — Android, iOS, and Windows platform files override this."
        Object subclass: #AgeSignalsNative
            instanceVariableNames: ''
            classVariableNames: ''.

        AgeSignalsNative class >> checkAgeSignals [
            <protocol: 'native-shared'>
            "Matches MAUI UseFakeForTesting VERIFIED adult scenario for Live / non-platform hosts."
            ^ #{
                #ok -> true.
                #declined -> false.
                #userStatus -> 'VERIFIED'.
                #minAge -> 18.
                #maxAge -> nil.
                #method -> 'GooglePlay'.
                #installId -> ''.
                #error -> ''.
                #source -> 'fake'
            }
        ]

        """;

    private const string AndroidNative =
        """
        "Real Play Age Signals via AgeSignalsPlayBridge (Kotlin + age-signals.aar)."
        AgeSignalsNative class >> checkAgeSignals [
            <protocol: 'native-android'>
            ^ AgeSignalsPlayBridge checkAgeSignals
        ]

        """;

    private const string IosNative =
        """
        "Apple Declared Age Range via AgeSignalsAppleBridge (Swift, iOS)."
        AgeSignalsNative class >> checkAgeSignals [
            <protocol: 'native-ios'>
            ^ AgeSignalsAppleBridge checkAgeSignals
        ]

        """;

    private const string WindowsNative =
        """
        "Windows User Age Consent via AgeSignalsWindowsBridge."
        AgeSignalsNative class >> checkAgeSignals [
            <protocol: 'native-windows'>
            ^ AgeSignalsWindowsBridge checkAgeSignals
        ]

        """;

    private const string MappingsJson =
        """
        [
          {
            "receiverType": "AgeSignalsPlayBridge",
            "selector": "checkAgeSignals",
            "kotlinTemplate": "AgeSignalsPlayBridge.checkAgeSignals()"
          },
          {
            "receiverType": "AgeSignalsAppleBridge",
            "selector": "checkAgeSignals",
            "swiftTemplate": "AgeSignalsAppleBridge.checkAgeSignals()"
          },
          {
            "receiverType": "AgeSignalsWindowsBridge",
            "selector": "checkAgeSignals",
            "csharpTemplate": "AgeSignalsMauiServiceAdapter.Check()",
            "csharpDesktopTemplate": "new System.Collections.Generic.Dictionary<string, object?> { [\"ok\"] = true, [\"declined\"] = false, [\"userStatus\"] = \"VERIFIED\", [\"minAge\"] = 18, [\"maxAge\"] = null, [\"method\"] = \"GooglePlay\", [\"installId\"] = \"\", [\"error\"] = \"\", [\"source\"] = \"fake\" }"
          }
        ]
        """;

    internal const string AppleBridgeSwift =
        """
        import Foundation
        #if canImport(UIKit)
        import UIKit
        #endif
        #if canImport(DeclaredAgeRange)
        import DeclaredAgeRange
        #endif

        public enum AgeSignalsAppleBridge {
            public static func checkAgeSignals() -> [String: Any?] {
                #if os(iOS) && canImport(DeclaredAgeRange)
                return DeclaredAgeRangeQuery.run(minimumAge: 13)
                #else
                return unavailable("Declared Age Range is available on iOS.")
                #endif
            }

            static func unavailable(_ message: String) -> [String: Any?] {
                [
                    "ok": false, "declined": false, "userStatus": "",
                    "minAge": nil, "maxAge": nil, "method": "AppleDeclaredAgeRange",
                    "installId": "", "error": message, "source": "apple"
                ]
            }
        }

        #if os(iOS) && canImport(DeclaredAgeRange)
        enum DeclaredAgeRangeQuery {
            static func run(minimumAge: Int) -> [String: Any?] {
                let controller: UIViewController? = {
                    if Thread.isMainThread { return keyController() }
                    return DispatchQueue.main.sync { keyController() }
                }()
                guard let controller else {
                    return AgeSignalsAppleBridge.unavailable("Unable to get UIViewController. Ensure the app is running with a visible window.")
                }
                let semaphore = DispatchSemaphore(value: 0)
                var payload = AgeSignalsAppleBridge.unavailable("No response received")
                Task {
                    do {
                        let response = try await AgeRangeService.shared.requestAgeRange(ageGates: minimumAge, in: controller)
                        switch response {
                        case .declinedSharing:
                            payload = [
                                "ok": false, "declined": true, "userStatus": "",
                                "minAge": nil, "maxAge": nil, "method": "AppleDeclaredAgeRange",
                                "installId": "", "error": "User declined to share age information", "source": "apple"
                            ]
                        case .sharing(let range):
                            let lower = range.lowerBound ?? 0
                            let upper = range.upperBound
                            let meets = lower >= minimumAge
                            payload = [
                                "ok": meets, "declined": false, "userStatus": "",
                                "minAge": lower, "maxAge": upper, "method": "AppleDeclaredAgeRange",
                                "installId": "",
                                "error": meets ? "" : "Age requirement not met. Required: \(minimumAge)+",
                                "source": "apple"
                            ]
                        @unknown default:
                            payload = AgeSignalsAppleBridge.unavailable("Unknown response type")
                        }
                    } catch {
                        payload = AgeSignalsAppleBridge.unavailable("Declared Age Range API error:\n\(error.localizedDescription)")
                    }
                    semaphore.signal()
                }
                semaphore.wait()
                return payload
            }

            private static func keyController() -> UIViewController? {
                let scene = UIApplication.shared.connectedScenes
                    .compactMap { $0 as? UIWindowScene }
                    .first { $0.activationState == .foregroundActive }
                return scene?.windows.first { $0.isKeyWindow }?.rootViewController
            }
        }
        #endif

        """;

    internal const string WindowsBridgeCs =
        """
        using System.Collections;
        using System.Reflection;

        public static class AgeSignalsWindowsBridge
        {
            public static Dictionary<string, object?> CheckAgeSignals()
            {
                if (!OperatingSystem.IsWindows())
                    return Fail("Windows age consent is only available on Windows.");

                var userType = Type.GetType("Windows.System.User, Windows, ContentType=WindowsRuntime");
                var groupType = Type.GetType("Windows.System.UserAgeConsentGroup, Windows, ContentType=WindowsRuntime");
                if (userType is null || groupType is null)
                    return Fail("Windows.System.User is not available. Use a Windows app target and declare the UserAccountInformation capability.");

                try
                {
                    var findAll = userType.GetMethod("FindAllAsync", Type.EmptyTypes)
                        ?? throw new MissingMethodException(userType.FullName, "FindAllAsync");
                    object? current = null;
                    if (Wait(findAll.Invoke(null, null)) is IEnumerable users)
                    {
                        foreach (var user in users)
                        {
                            current = user;
                            break;
                        }
                    }
                    if (current is null)
                        return Fail("No user logged in");

                    if (Consent(current, groupType, "Adult") == "Included")
                        return Ok(18, null);
                    if (Consent(current, groupType, "Minor") == "Included")
                        return Ok(13, 17);
                    return Consent(current, groupType, "Child") switch
                    {
                        "Included" => Ok(0, 12),
                        "NotIncluded" => Fail("User does not belong to any age consent group"),
                        "Unknown" => Fail("Age information not available."),
                        "NotEnforced" => Fail("Age consent groups not enforced in this region"),
                        "Ambiguous" => Fail("Age consent group information is ambiguous"),
                        _ => Fail("Unable to determine age consent group")
                    };
                }
                catch (Exception ex)
                {
                    return Fail(ex.InnerException?.Message ?? ex.Message);
                }
            }

            private static string? Consent(object user, Type groupType, string name)
            {
                var method = user.GetType().GetMethod("CheckUserAgeConsentGroupAsync")
                    ?? throw new MissingMethodException(user.GetType().FullName, "CheckUserAgeConsentGroupAsync");
                return Wait(method.Invoke(user, new[] { Enum.Parse(groupType, name) }))?.ToString();
            }

            private static object? Wait(object? operation)
            {
                if (operation is null) return null;
                var opType = operation.GetType();
                var resultType = opType.GetInterfaces()
                    .FirstOrDefault(t => t.IsGenericType && t.Name.StartsWith("IAsyncOperation", StringComparison.Ordinal))
                    ?.GetGenericArguments().FirstOrDefault();
                var extensions = Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime");
                if (extensions is not null && resultType is not null)
                {
                    var asTask = extensions.GetMethods(BindingFlags.Public | BindingFlags.Static)
                        .FirstOrDefault(m => m.Name == "AsTask" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);
                    if (asTask is not null)
                    {
                        var task = (Task)asTask.MakeGenericMethod(resultType).Invoke(null, new[] { operation })!;
                        task.GetAwaiter().GetResult();
                        return task.GetType().GetProperty("Result")?.GetValue(task);
                    }
                }
                return opType.GetMethod("GetResults")?.Invoke(operation, null);
            }

            private static Dictionary<string, object?> Ok(int minAge, int? maxAge) => new()
            {
                ["ok"] = true, ["declined"] = false, ["userStatus"] = "",
                ["minAge"] = minAge, ["maxAge"] = maxAge, ["method"] = "WindowsAgeConsent",
                ["installId"] = "", ["error"] = "", ["source"] = "windows"
            };

            private static Dictionary<string, object?> Fail(string message) => new()
            {
                ["ok"] = false, ["declined"] = false, ["userStatus"] = "",
                ["minAge"] = null, ["maxAge"] = null, ["method"] = "WindowsAgeConsent",
                ["installId"] = "", ["error"] = message, ["source"] = "windows"
            };
        }

        """;

    internal const string MauiServiceAdapterCs =
        """
        using System.Reflection;

        /// <summary>
        /// MAUI C# target. Calls AgeSignals.Services.AgeSignalService from the MAUI project.
        /// Live / C# Desktop does not use this type; its interop template stays the fake VERIFIED dict.
        /// </summary>
        public static class AgeSignalsMauiServiceAdapter
        {
            public static Dictionary<string, object?> Check()
            {
                var serviceType = ResolveServiceType()
                    ?? throw new InvalidOperationException(
                        "MAUI C# age signals must call AgeSignals.Services.AgeSignalService from Services/. The assembly was not loaded.");

                var service = Create(serviceType);
                var method = serviceType.GetMethods().First(m =>
                    m.Name == "RequestAgeVerificationAsync"
                    && m.GetParameters().Length == 1
                    && m.GetParameters()[0].ParameterType == typeof(int));
                var task = (Task)method.Invoke(service, new object[] { 13 })!;
                task.GetAwaiter().GetResult();
                var result = task.GetType().GetProperty("Result")?.GetValue(task)
                    ?? throw new InvalidOperationException("AgeSignalService returned no result.");
                return Map(result);
            }

            private static Type? ResolveServiceType()
            {
                var loaded = Type.GetType("AgeSignals.Services.AgeSignalService, AgeSignals");
                if (loaded is not null)
                    return loaded;
                return AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("AgeSignals.Services.AgeSignalService"))
                    .FirstOrDefault(t => t is not null);
            }

            private static object Create(Type serviceType)
            {
                var ctor = serviceType.GetConstructors().FirstOrDefault(c => c.GetParameters().Length == 1);
                if (ctor is null)
                    return Activator.CreateInstance(serviceType)!;
                var logger = NullLogger(ctor.GetParameters()[0].ParameterType);
                return ctor.Invoke(new[] { logger });
            }

            private static object? NullLogger(Type loggerType)
            {
                if (!loggerType.IsGenericType)
                    return null;
                var nullLogger = Type.GetType("Microsoft.Extensions.Logging.Abstractions.NullLogger`1, Microsoft.Extensions.Logging.Abstractions");
                if (nullLogger is null)
                    return null;
                var closed = nullLogger.MakeGenericType(loggerType.GetGenericArguments()[0]);
                return closed.GetProperty("Instance")?.GetValue(null);
            }

            private static Dictionary<string, object?> Map(object result)
            {
                bool Flag(string name) => result.GetType().GetProperty(name)?.GetValue(result) is true;
                object? Prop(string name) => result.GetType().GetProperty(name)?.GetValue(result);
                var error = Prop("ErrorMessage")?.ToString() ?? "";
                return new Dictionary<string, object?>
                {
                    ["ok"] = Flag("IsSuccess"),
                    ["declined"] = Flag("UserDeclined"),
                    ["userStatus"] = Prop("UserStatus")?.ToString() ?? "",
                    ["minAge"] = Prop("MinAge"),
                    ["maxAge"] = Prop("MaxAge"),
                    ["method"] = Prop("VerificationMethod")?.ToString() ?? "",
                    ["installId"] = Prop("InstallId")?.ToString() ?? "",
                    ["error"] = error,
                    ["source"] = "maui"
                };
            }
        }

        """;
}
