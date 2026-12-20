using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Threading;
using MigrationDashboard.ViewModels;

namespace MigrationDashboard;

internal sealed class AvaloniaDashboardHost(TopLevel topLevel) : IDashboardHost
{
    public async Task SetClipboardTextAsync(string text)
    {
        if (topLevel.Clipboard is { } clipboard)
            await clipboard.SetTextAsync(text);
    }

    public void OpenFile(string path)
    {
        var opener = OperatingSystem.IsMacOS() ? "open" : OperatingSystem.IsWindows() ? "explorer" : "xdg-open";
        Process.Start(new ProcessStartInfo(opener, $"\"{path}\"") { UseShellExecute = false });
    }

    public void Post(Action action) => Dispatcher.UIThread.Post(action);
}
