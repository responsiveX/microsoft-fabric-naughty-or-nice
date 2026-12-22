using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Scenarios;

namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary><c>DELETE /api/scenarios/{scenarioName}</c>: stops a scenario. Reports already sent stay sent.</summary>
public static class StopScenarioEndpoint
{
    public static Results<NoContent, ProblemHttpResult> Handle(
        [FromRoute] string scenarioName,
        [FromServices] ScenarioRunner runner
    )
    {
        if (!BehaviourReportSerializer.TryParseWireName(scenarioName, out var scenario))
        {
            return Problems.UnknownScenario();
        }

        return runner.Stop(scenario)
            ? TypedResults.NoContent()
            : Problems.Create(
                StatusCodes.Status404NotFound,
                "Scenario Not Running",
                $"{BehaviourReportSerializer.GetWireName(scenario)} is not running."
            );
    }
}
