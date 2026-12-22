using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NorthPole.Hotline.Background;

namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary>
/// <c>PUT /api/background/rate</c>: changes the random delay between two background reports until
/// the app restarts. The change takes effect at once, also while the reports are stopped.
/// </summary>
public static class SetBackgroundRateEndpoint
{
    private const string ExampleBody = "{ \"minDelayMilliseconds\": 150, \"maxDelayMilliseconds\": 500 }";

    public static async Task<Results<Ok<BackgroundStatus>, ProblemHttpResult>> Handle(
        HttpRequest request,
        [FromServices] BackgroundSettings settings,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(settings);

        // The body is read here, not bound, so a bad body gets the same problem response in every
        // environment, with an example of a good one.
        SetBackgroundRateRequest? body = null;
        if (request.HasJsonContentType())
        {
            try
            {
                body = await request.ReadFromJsonAsync<SetBackgroundRateRequest>(cancellationToken);
            }
            catch (JsonException)
            {
            }
        }

        if (body is null)
        {
            return Problems.Create(StatusCodes.Status400BadRequest, "Invalid body", $"Send JSON such as {ExampleBody}.");
        }

        var current = settings.DelayRange;
        var minDelay = body.MinDelayMilliseconds is { } min ? TimeSpan.FromMilliseconds(min) : current.MinDelay;
        var maxDelay = body.MaxDelayMilliseconds is { } max ? TimeSpan.FromMilliseconds(max) : current.MaxDelay;

        if (minDelay < ReportDelayRange.MinAllowedDelay || maxDelay > ReportDelayRange.MaxAllowedDelay || minDelay > maxDelay)
        {
            return Problems.Create(
                StatusCodes.Status400BadRequest,
                "Invalid rate",
                $"The delays must be from {ReportDelayRange.MinAllowedDelay.TotalMilliseconds} to "
                    + $"{ReportDelayRange.MaxAllowedDelay.TotalMilliseconds} milliseconds, and "
                    + $"minDelayMilliseconds ({minDelay.TotalMilliseconds}) must not be greater than "
                    + $"maxDelayMilliseconds ({maxDelay.TotalMilliseconds})."
            );
        }

        settings.SetDelayRange(new ReportDelayRange(minDelay, maxDelay));
        return TypedResults.Ok(BackgroundStatus.From(settings));
    }
}
