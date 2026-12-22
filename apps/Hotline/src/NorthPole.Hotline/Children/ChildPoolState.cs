namespace NorthPole.Hotline.Children;

/// <summary>The child pool in use, and when it was loaded. A new pool replaces the old one in one step.</summary>
public sealed class ChildPoolState
{
    private volatile Snapshot _snapshot = new(ChildPool.Empty, null);

    public ChildPool Pool => _snapshot.Pool;

    /// <summary>When the pool was loaded, or <see langword="null"/> before the first load.</summary>
    public DateTimeOffset? Loaded => _snapshot.Loaded;

    public void Replace(ChildPool pool, DateTimeOffset loaded)
    {
        ArgumentNullException.ThrowIfNull(pool);

        _snapshot = new Snapshot(pool, loaded);
    }

    private sealed record Snapshot(ChildPool Pool, DateTimeOffset? Loaded);
}
