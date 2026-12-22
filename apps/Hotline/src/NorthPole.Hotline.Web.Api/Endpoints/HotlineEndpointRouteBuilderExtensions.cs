using NorthPole.Hotline.Web.Api.Endpoints;

namespace Microsoft.AspNetCore.Routing;

public static class HotlineEndpointRouteBuilderExtensions
{
    /// <summary>The OpenAPI tag, and so the Swagger page section, of the Hotline control endpoints.</summary>
    public const string Tag = "Ho Ho Hotline";

    /// <summary>Maps the <c>/api</c> control endpoints.</summary>
    public static IEndpointRouteBuilder MapHotlineEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var api = endpoints
            .MapGroup("/api")
            .WithTags(Tag);

        api.MapPost("/scenarios/{scenarioName}", StartScenarioEndpoint.Handle)
            .WithName("StartScenario")
            .WithSummary("Starts the siblingSpree or bubbleFlip scenario.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        api.MapDelete("/scenarios/{scenarioName}", StopScenarioEndpoint.Handle)
            .WithName("StopScenario")
            .WithSummary("Stops a scenario. Reports already sent stay sent.")
            .ProducesProblem(StatusCodes.Status404NotFound);

        api.MapGet("/background", GetBackgroundEndpoint.Handle)
            .WithName("GetBackground")
            .WithSummary("Returns the background report settings.");

        api.MapPost("/background/start", StartBackgroundEndpoint.Handle)
            .WithName("StartBackground")
            .WithSummary("Starts the background reports.");

        api.MapPost("/background/stop", StopBackgroundEndpoint.Handle)
            .WithName("StopBackground")
            .WithSummary("Stops the background reports.");

        api.MapPut("/background/rate", SetBackgroundRateEndpoint.Handle)
            .WithName("SetBackgroundRate")
            .WithSummary("Changes the random delay between two background reports until the app restarts.")
            .Accepts<SetBackgroundRateRequest>("application/json")
            .ProducesProblem(StatusCodes.Status400BadRequest);

        api.MapPost("/pool/refresh", RefreshChildPoolEndpoint.Handle)
            .WithName("RefreshChildPool")
            .WithSummary("Loads a new child pool from the Children's Registry.")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        api.MapGet("/status", GetStatusEndpoint.Handle)
            .WithName("GetStatus")
            .WithSummary("Returns the background settings, the pool, the sent reports, the scenario progress and the WRAP records.");

        return endpoints;
    }
}
