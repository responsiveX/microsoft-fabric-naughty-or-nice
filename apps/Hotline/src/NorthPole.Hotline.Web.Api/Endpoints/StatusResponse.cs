namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary>The body of <c>GET /api/status</c>.</summary>
public sealed record StatusResponse(
    BackgroundStatus Background,
    PoolStatus Pool,
    PublisherStatus Publisher,
    IReadOnlyList<ScenarioStatus> Scenarios,
    WorkshopStatus Workshop
);
