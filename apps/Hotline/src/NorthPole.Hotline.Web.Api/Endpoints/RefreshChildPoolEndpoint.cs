using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NorthPole.Hotline.Children;

namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary><c>POST /api/pool/refresh</c>: loads a new child pool from the registry.</summary>
public static class RefreshChildPoolEndpoint
{
    public static async Task<Results<Ok<PoolStatus>, ProblemHttpResult>> Handle(
        [FromServices] ChildPoolLoader loader,
        [FromServices] ChildPoolState poolState,
        CancellationToken cancellationToken
    )
    {
        // A cancelled load leaves the current pool in place, so cancellation is safe here.
        return await loader.Load(cancellationToken)
            ? TypedResults.Ok(new PoolStatus(poolState.Pool.Count, poolState.Loaded))
            : Problems.Create(
                StatusCodes.Status503ServiceUnavailable,
                "Registry unavailable",
                "The child pool could not be loaded. The app keeps the current pool; see the logs for the error."
            );
    }
}
