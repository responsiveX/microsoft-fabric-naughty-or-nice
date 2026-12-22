using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NorthPole.Hotline.Background;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Messaging.Abstractions;
using Microsoft.Extensions.Options;
using NorthPole.Hotline.Scenarios;
using NorthPole.Hotline.Web.Api.Workshop;
using NorthPole.Hotline.Workshop;

namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary>
/// <c>GET /api/status</c>: background settings, pool, sent reports, scenario progress, and the
/// Workshop API records.
/// </summary>
public static class GetStatusEndpoint
{
    public static Ok<StatusResponse> Handle(
        [FromServices] BackgroundSettings settings,
        [FromServices] ChildPoolState poolState,
        [FromServices] ScenarioRunner runner,
        [FromServices] IReportPublisherMetrics publisherMetrics,
        [FromServices] WorkshopRecordsState workshopState,
        [FromServices] IOptions<WorkshopApiOptions> workshopOptions
    ) =>
        TypedResults.Ok(new StatusResponse(
            BackgroundStatus.From(settings),
            new PoolStatus(poolState.Pool.Count, poolState.Loaded),
            new PublisherStatus(publisherMetrics.SentEventCount, publisherMetrics.FailedEventCount),
            runner
                .GetProgress()
                .Select(progress => new ScenarioStatus(
                    BehaviourReportSerializer.GetWireName(progress.Scenario),
                    progress.Started,
                    progress.ReportsSent,
                    progress.ReportCount,
                    progress.IsComplete
                ))
                .ToArray(),
            new WorkshopStatus(
                workshopState.Records is not null,
                workshopState.Records?.Count ?? 0,
                workshopState.Loaded,
                workshopState.LastLoadError,
                !string.IsNullOrWhiteSpace(workshopOptions.Value.OutageMessage)
            )
        ));
}
