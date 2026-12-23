using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Scenarios;

namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary><c>POST /api/scenarios/{scenarioName}</c>: starts <c>siblingSpree</c> or <c>bubbleFlip</c>.</summary>
public static partial class StartScenarioEndpoint
{
    public static async Task<Results<Accepted, ProblemHttpResult>> Handle(
        [FromRoute] string scenarioName,
        [FromServices] ScenarioLauncher launcher,
        [FromServices] ILoggerFactory loggerFactory,
        CancellationToken cancellationToken
    )
    {
        if (!BehaviourReportSerializer.TryParseWireName(scenarioName, out var scenario))
        {
            return Problems.UnknownScenario();
        }

        // From here on, the wire name comes from the parsed value, not from the request.
        var wireName = BehaviourReportSerializer.GetWireName(scenario);

        ScenarioStartResult startResult;
        try
        {
            startResult = await launcher.Start(scenario, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogStartFailed(loggerFactory.CreateLogger(typeof(StartScenarioEndpoint)), exception, wireName);
            return Problems.Create(
                StatusCodes.Status503ServiceUnavailable,
                "Registry unavailable",
                $"{wireName} needs the Children's Registry, which could not be read. See the logs for the error."
            );
        }

        return startResult switch
        {
            ScenarioStartResult.Started => TypedResults.Accepted((string?)null),
            ScenarioStartResult.AlreadyInProgress => Problems.Create(
                StatusCodes.Status409Conflict,
                "Scenario in progress",
                $"{wireName} is still sending reports. Stop it first, or wait until it finishes."
            ),
            ScenarioStartResult.FeaturedChildNotFound => Problems.Create(
                StatusCodes.Status422UnprocessableEntity,
                "Featured child not found",
                $"{wireName} needs a featured child that is not in the Children's Registry. Load the registry first."
            ),
            var result => throw new InvalidOperationException($"Unexpected start result {result}."),
        };
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to start scenario {ScenarioName}")]
    private static partial void LogStartFailed(ILogger logger, Exception exception, string scenarioName);
}
