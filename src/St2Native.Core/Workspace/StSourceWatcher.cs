namespace St2Native.Core.Workspace;

/// <summary>
/// Watches <c>.st</c> files and <c>MigrationGaps/*.md</c> under a project and reports a burst of edits as one callback.
/// Browser saves and assistant writes both land here; <see cref="SmalltalkWorkspace.TryReloadIfSourcesChanged"/>
/// ignores a callback whose Smalltalk bytes already match the image. Gap markdown still needs a list reload.
/// </summary>
public sealed class StSourceWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly Timer _debounce;
    private readonly Action _onChanged;
    private readonly int _debounceMs;
    private int _disposed;

    public StSourceWatcher(string projectRoot, Action onChanged, int debounceMs = 200)
    {
        _onChanged = onChanged;
        _debounceMs = debounceMs;
        _debounce = new Timer(Fire, null, Timeout.Infinite, Timeout.Infinite);
        _watcher = new FileSystemWatcher(projectRoot)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime
        };
        _watcher.Changed += OnFs;
        _watcher.Created += OnFs;
        _watcher.Deleted += OnFs;
        _watcher.Renamed += OnRenamed;
        _watcher.EnableRaisingEvents = true;
    }

    private void OnRenamed(object sender, RenamedEventArgs e) => Schedule(e.FullPath);

    private void OnFs(object sender, FileSystemEventArgs e) => Schedule(e.FullPath);

    private void Schedule(string path)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;
        if (!IsWatchedPath(path))
            return;
        try
        {
            _debounce.Change(_debounceMs, Timeout.Infinite);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void Fire(object? state)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;
        try
        {
            _onChanged();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public static bool IsWatchedPath(string path)
    {
        if (SmalltalkWorkspace.IsEditedSource(path))
            return true;
        if (!path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            return false;
        var dir = Path.GetFileName(Path.GetDirectoryName(path));
        return string.Equals(dir, "MigrationGaps", StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        _watcher.EnableRaisingEvents = false;
        _watcher.Dispose();
        _debounce.Dispose();
    }
}
