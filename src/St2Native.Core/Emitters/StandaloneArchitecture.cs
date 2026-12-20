namespace St2Native.Core.Emitters;

/// <summary>
/// How Standalone Kotlin should present app logic. The team picks one per emit —
/// same .st workspace, different handoff shape.
/// </summary>
public enum StandaloneArchitecture
{
    /// <summary>
    /// TalkDSL / Elm style: typed Model, sealed Msg, pure update, view(model, dispatch).
    /// </summary>
    Mvu,

    /// <summary>
    /// Typical Compose: ViewModel + StateFlow / mutable state, screen calls ViewModel methods.
    /// </summary>
    ViewModel,

    /// <summary>
    /// Unidirectional data flow: sealed Action + pure reduce + ViewModel.dispatch(action).
    /// </summary>
    UdfReducer
}

public static class StandaloneArchitectureHelpers
{
    public static bool UsesViewModelHost(StandaloneArchitecture arch)
        => arch is StandaloneArchitecture.ViewModel or StandaloneArchitecture.UdfReducer;

    public static string ParseCli(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return nameof(StandaloneArchitecture.Mvu);
        return value.Trim().ToLowerInvariant() switch
        {
            "mvu" or "elm" or "tea" => nameof(StandaloneArchitecture.Mvu),
            "viewmodel" or "vm" or "stateflow" or "compose" => nameof(StandaloneArchitecture.ViewModel),
            "udf" or "reducer" or "udf-reducer" or "udfreducer" => nameof(StandaloneArchitecture.UdfReducer),
            _ => value
        };
    }

    public static bool TryParse(string? value, out StandaloneArchitecture arch)
    {
        arch = StandaloneArchitecture.Mvu;
        if (string.IsNullOrWhiteSpace(value)) return true;
        switch (value.Trim().ToLowerInvariant())
        {
            case "mvu":
            case "elm":
            case "tea":
                arch = StandaloneArchitecture.Mvu;
                return true;
            case "viewmodel":
            case "vm":
            case "stateflow":
            case "compose":
                arch = StandaloneArchitecture.ViewModel;
                return true;
            case "udf":
            case "reducer":
            case "udf-reducer":
            case "udfreducer":
                arch = StandaloneArchitecture.UdfReducer;
                return true;
            default:
                return Enum.TryParse(value, ignoreCase: true, out arch);
        }
    }
}
