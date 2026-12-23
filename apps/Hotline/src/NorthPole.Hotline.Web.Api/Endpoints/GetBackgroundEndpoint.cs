using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NorthPole.Hotline.Background;

namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary><c>GET /api/background</c>: returns the background report settings.</summary>
public static class GetBackgroundEndpoint
{
    public static Ok<BackgroundStatus> Handle([FromServices] BackgroundSettings settings) =>
        TypedResults.Ok(BackgroundStatus.From(settings));
}
