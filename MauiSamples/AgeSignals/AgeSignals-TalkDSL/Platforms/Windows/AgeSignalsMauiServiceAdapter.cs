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
