using NorthPole.Hotline.Data.Abstractions;

namespace NorthPole.Hotline.Workshop;

/// <summary>One page of production records for one country.</summary>
/// <param name="CountryCode">The country, as the records spell it, or as requested when it has no records.</param>
/// <param name="Page">The requested page, starting at 1.</param>
/// <param name="PageSize">The number of records on a full page. 0 when the country has no records.</param>
/// <param name="TotalPages">The number of pages for the country. 0 when it has no records.</param>
/// <param name="TotalRecords">The number of records for the country.</param>
/// <param name="Records">The records on the page, in file order. Empty past the last page.</param>
public sealed record ProductionPage(
    string CountryCode,
    int Page,
    int PageSize,
    int TotalPages,
    int TotalRecords,
    IReadOnlyList<WorkshopApiRecord> Records
)
{
    public bool HasNextPage => Page < TotalPages;
}
