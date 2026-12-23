using System.Text.Json.Serialization;

namespace NorthPole.Hotline.Web.Api.Workshop;

/// <summary>The body of <c>GET /api/production</c>: one page of production records for one country.</summary>
/// <param name="NextLink">The URL of the next page. The key is left out on the last page.</param>
public sealed record ProductionResponse(
    string CountryCode,
    int Page,
    int PageSize,
    int TotalPages,
    int TotalRecords,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Uri? NextLink,
    IReadOnlyList<ProductionRecordResponse> Records
);
