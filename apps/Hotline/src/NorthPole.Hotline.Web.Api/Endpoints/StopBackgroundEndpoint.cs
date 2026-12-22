using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NorthPole.Hotline.Background;

namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary>
/// <c>POST /api/background/stop</c>: stops the background reports until they are started again or
/// the app restarts. Scenarios keep running. Stopping reports that are already stopped changes nothing.
/// </summary>
public static class StopBackgroundEndpoint
{
    public static Ok<BackgroundStatus> Handle([FromServices] BackgroundSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        settings.Stop();
        return TypedResults.Ok(BackgroundStatus.From(settings));
    }
}
