using NorthPole.Hotline.Web.Api.Workshop;

namespace Microsoft.AspNetCore.Routing;

public static class WorkshopEndpointRouteBuilderExtensions
{
    /// <summary>The OpenAPI tag, and so the Swagger page section, of the Workshop API endpoints.</summary>
    public const string Tag = "WRAP";

    /// <summary>
    /// Maps the Workshop API under <c>/api</c>. It is anonymous and read-only, because its
    /// data is synthetic.
    /// </summary>
    public static IEndpointRouteBuilder MapWorkshopEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var api = endpoints.MapGroup("/api").WithTags(Tag);

        api.MapGet("/production", GetProductionEndpoint.Handle)
            .WithName("GetProduction")
            .WithSummary("Returns one page of the elves' production records for a country.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return endpoints;
    }
}
