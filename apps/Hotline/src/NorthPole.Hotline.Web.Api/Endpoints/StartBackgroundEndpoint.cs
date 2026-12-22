using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NorthPole.Hotline.Background;

namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary>
/// <c>POST /api/background/start</c>: starts the background reports until the app restarts.
/// Starting reports that already run changes nothing.
/// </summary>
public static class StartBackgroundEndpoint
{
    public static Ok<BackgroundStatus> Handle([FromServices] BackgroundSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        settings.Start();
        return TypedResults.Ok(BackgroundStatus.From(settings));
    }
}
