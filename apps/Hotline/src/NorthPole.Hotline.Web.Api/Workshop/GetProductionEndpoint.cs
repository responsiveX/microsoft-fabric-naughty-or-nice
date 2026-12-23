using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Web.Api.Endpoints;
using NorthPole.Hotline.Workshop;

namespace NorthPole.Hotline.Web.Api.Workshop;

/// <summary>
/// <c>GET /api/production?countryCode=AU&amp;page=2</c>: one page of the elves' production records.
/// Anonymous and read-only. Returns 503 during the staged outage or before the records are loaded.
/// </summary>
public static class GetProductionEndpoint
{
    public static Results<Ok<ProductionResponse>, ValidationProblem, ProblemHttpResult> Handle(
        [FromQuery] string? countryCode,
        [FromQuery] string? page,
        HttpRequest request,
        [FromServices] WorkshopRecordsState state,
        [FromServices] IOptions<WorkshopApiOptions> options
    )
    {
        // The outage comes first: a server that "is down" answers nothing else.
        if (!string.IsNullOrWhiteSpace(options.Value.OutageMessage))
        {
            return Problems.Create(StatusCodes.Status503ServiceUnavailable, "Workshop API Unavailable", options.Value.OutageMessage);
        }

        if (!ProductionPageQuery.TryParse(countryCode, page, out var query, out var errors))
        {
            return TypedResults.ValidationProblem(errors.ToDictionary());
        }

        if (state.Records is not { } records)
        {
            return Problems.Create(
                StatusCodes.Status503ServiceUnavailable,
                "Workshop Records Not Loaded",
                "The Workshop API records are not loaded yet. Try again in a minute."
            );
        }

        var result = records.GetPage(query.CountryCode, query.Page);
        return TypedResults.Ok(new ProductionResponse(
            result.CountryCode,
            result.Page,
            result.PageSize,
            result.TotalPages,
            result.TotalRecords,
            result.HasNextPage ? CreateNextLink(request, result) : null,
            result.Records.Select(ToResponse).ToArray()
        ));
    }

    private static Uri CreateNextLink(HttpRequest request, ProductionPage page)
    {
        var query = QueryString.Create([
            new KeyValuePair<string, string?>("countryCode", page.CountryCode),
            new KeyValuePair<string, string?>("page", (page.Page + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ]);

        return new Uri(UriHelper.BuildAbsolute(request.Scheme, request.Host, request.PathBase, request.Path, query));
    }

    private static ProductionRecordResponse ToResponse(WorkshopApiRecord record) =>
        new(
            record.ReportId,
            record.CountryCode,
            record.WorkbenchName,
            record.GiftTier,
            record.AgeRange,
            ToJson(RawQuantity.From(record.GiftsOnHand)),
            ToJson(RawQuantity.From(record.ProductionRatePerDay)),
            ToJson(RawQuantity.From(record.ElvesAssigned)),
            record.ReportedAt,
            record.ReportedBy
        );

    private static JsonValue? ToJson(RawQuantity quantity) =>
        quantity.Number is { } number ? JsonValue.Create(number)
        : quantity.Text is { } text ? JsonValue.Create(text)
        : null;
}
