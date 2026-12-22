namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary>The progress of one scenario. <c>Scenario</c> is the wire name, for example <c>siblingSpree</c>.</summary>
public sealed record ScenarioStatus(
    string Scenario,
    DateTimeOffset Started,
    int ReportsSent,
    int ReportCount,
    bool IsComplete
);
