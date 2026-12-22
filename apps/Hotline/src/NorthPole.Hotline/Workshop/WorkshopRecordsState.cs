namespace NorthPole.Hotline.Workshop;

/// <summary>
/// The Workshop API records in use, when they were loaded, and the last load error. A new set
/// replaces the old one in one step.
/// </summary>
public sealed class WorkshopRecordsState
{
    private volatile Snapshot _snapshot = new(null, null, null);

    /// <summary>The records, or <see langword="null"/> until the first successful load.</summary>
    public WorkshopRecordSet? Records => _snapshot.Records;

    /// <summary>When the records were loaded, or <see langword="null"/> before the first successful load.</summary>
    public DateTimeOffset? Loaded => _snapshot.Loaded;

    /// <summary>Why the last load failed, or <see langword="null"/> if it succeeded or none has run.</summary>
    public string? LastLoadError => _snapshot.LastLoadError;

    public void Replace(WorkshopRecordSet records, DateTimeOffset loaded)
    {
        ArgumentNullException.ThrowIfNull(records);

        _snapshot = new Snapshot(records, loaded, null);
    }

    /// <summary>Records a failed load. Records that are already loaded stay in use.</summary>
    public void RecordLoadFailure(string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);

        _snapshot = _snapshot with { LastLoadError = error };
    }

    private sealed record Snapshot(WorkshopRecordSet? Records, DateTimeOffset? Loaded, string? LastLoadError);
}
