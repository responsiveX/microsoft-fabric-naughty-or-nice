using Microsoft.AspNetCore.Http.HttpResults;

namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary>Creates RFC 9457 problem responses for the endpoints.</summary>
internal static class Problems
{
    public static ProblemHttpResult Create(int status, string title, string detail) =>
        TypedResults.Problem(detail: detail, statusCode: status, title: title);

    public static ProblemHttpResult UnknownScenario() =>
        Create(
            StatusCodes.Status404NotFound,
            "Scenario Not Found",
            "There is no scenario with that name. Use siblingSpree or bubbleFlip."
        );
}
