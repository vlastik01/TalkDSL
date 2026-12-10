using Xunit;

namespace St2Native.Core.Tests;

/// <summary>
/// Runs when the app repository is cloned next to the TalkDSL folder.
/// </summary>
public sealed class OptionalSiblingAppFactAttribute : FactAttribute
{
    public OptionalSiblingAppFactAttribute(string appName)
    {
        if (SiblingAppCheckout.TryFindApp(appName) is null)
            Skip = $"Optional. Clone {appName} as a sibling of the TalkDSL folder.";
    }
}
