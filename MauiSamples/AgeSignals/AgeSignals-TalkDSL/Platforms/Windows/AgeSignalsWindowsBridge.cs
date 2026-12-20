using System.Collections;
using System.Reflection;

/// <summary>
/// TalkDSL binding for MAUI AgeSignalService.Windows (User age consent).
/// Compiles without the Windows SDK. The WinRT types are invoked when the host provides them.
/// </summary>
public static class AgeSignalsWindowsBridge
{
    public static Dictionary<string, object?> CheckAgeSignals()
    {
        if (!OperatingSystem.IsWindows())
            return Fail("Windows age consent is only available on Windows.");

        var userType = Type.GetType("Windows.System.User, Windows, ContentType=WindowsRuntime");
        var groupType = Type.GetType("Windows.System.UserAgeConsentGroup, Windows, ContentType=WindowsRuntime");
        if (userType is null || groupType is null)
        {
            return Fail(
                "Windows.System.User is not available.\n" +
                "Use a Windows app target and declare the UserAccountInformation capability.");
        }

        try
        {
            var findAll = userType.GetMethod("FindAllAsync", Type.EmptyTypes)
                ?? throw new MissingMethodException(userType.FullName, "FindAllAsync");
            var users = Wait(findAll.Invoke(null, null)) as IEnumerable;
            object? current = null;
            if (users is not null)
            {
                foreach (var user in users)
                {
                    current = user;
                    break;
                }
            }

            if (current is null)
                return Fail("No user logged in");

            var adult = Consent(current, groupType, "Adult");
            if (adult == "Included")
                return Ok(18, null, "");

            var minor = Consent(current, groupType, "Minor");
            if (minor == "Included")
                return Ok(13, 17, "");

            return ChildOrFailure(current, groupType);
        }
        catch (UnauthorizedAccessException)
        {
            return Fail(
                "Access denied.\n" +
                "Ensure UserAccountInformation capability is declared in Package.appxmanifest");
        }
        catch (TargetInvocationException ex) when (ex.InnerException is UnauthorizedAccessException)
        {
            return Fail(
                "Access denied.\n" +
                "Ensure UserAccountInformation capability is declared in Package.appxmanifest");
        }
        catch (Exception ex)
        {
            return Fail(ex.InnerException?.Message ?? ex.Message);
        }
    }

    private static Dictionary<string, object?> ChildOrFailure(object user, Type groupType)
    {
        var child = Consent(user, groupType, "Child");
        return child switch
        {
            "Included" => Ok(0, 12, ""),
            "NotIncluded" => Fail("User does not belong to any age consent group"),
            "Unknown" => Fail(
                "Age information not available.\n" +
                "User should configure age in Microsoft account settings."),
            "NotEnforced" => Fail("Age consent groups not enforced in this region"),
            "Ambiguous" => Fail("Age consent group information is ambiguous"),
            _ => Fail("Unable to determine age consent group")
        };
    }

    private static string? Consent(object user, Type groupType, string name)
    {
        var group = Enum.Parse(groupType, name);
        var method = user.GetType().GetMethod("CheckUserAgeConsentGroupAsync")
            ?? throw new MissingMethodException(user.GetType().FullName, "CheckUserAgeConsentGroupAsync");
        return Wait(method.Invoke(user, new[] { group }))?.ToString();
    }

    private static object? Wait(object? operation)
    {
        if (operation is null)
            return null;

        var opType = operation.GetType();
        var resultType = opType.GetInterfaces()
            .FirstOrDefault(t => t.IsGenericType && t.Name.StartsWith("IAsyncOperation", StringComparison.Ordinal))
            ?.GetGenericArguments()
            .FirstOrDefault();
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

        var status = opType.GetProperty("Status")?.GetValue(operation)?.ToString();
        if (status is not null && status != "Completed")
            throw new TimeoutException("Windows age consent call did not complete.");
        return opType.GetMethod("GetResults")?.Invoke(operation, null);
    }

    private static Dictionary<string, object?> Ok(int minAge, int? maxAge, string error) => new()
    {
        ["ok"] = true,
        ["declined"] = false,
        ["userStatus"] = "",
        ["minAge"] = minAge,
        ["maxAge"] = maxAge,
        ["method"] = "WindowsAgeConsent",
        ["installId"] = "",
        ["error"] = error,
        ["source"] = "windows"
    };

    private static Dictionary<string, object?> Fail(string message) => new()
    {
        ["ok"] = false,
        ["declined"] = false,
        ["userStatus"] = "",
        ["minAge"] = null,
        ["maxAge"] = null,
        ["method"] = "WindowsAgeConsent",
        ["installId"] = "",
        ["error"] = message,
        ["source"] = "windows"
    };
}
