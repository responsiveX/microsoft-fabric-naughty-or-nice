namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary>Whether the Workshop API can serve records, and why not.</summary>
/// <param name="IsLoaded">Whether the records are loaded.</param>
/// <param name="RecordCount">The number of records in every country. 0 before the first load.</param>
/// <param name="Loaded">When the records were loaded, or <see langword="null"/> before the first load.</param>
/// <param name="LastLoadError">Why the last load failed, or <see langword="null"/>.</param>
/// <param name="IsOutage">Whether the staged outage is on (<c>WorkshopApi:OutageMessage</c> has a value).</param>
public sealed record WorkshopStatus(
    bool IsLoaded,
    int RecordCount,
    DateTimeOffset? Loaded,
    string? LastLoadError,
    bool IsOutage
);
