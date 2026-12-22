using NorthPole.Hotline.Messaging.Abstractions;

namespace NorthPole.Hotline.Scenarios;

/// <summary>How far a scenario has got.</summary>
public sealed record ScenarioProgress(
    DemoScenario Scenario,
    DateTimeOffset Started,
    int ReportsSent,
    int ReportCount
)
{
    public bool IsComplete => ReportsSent >= ReportCount;
}
