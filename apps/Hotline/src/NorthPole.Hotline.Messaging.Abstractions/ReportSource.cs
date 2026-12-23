namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>Generator metadata, for troubleshooting only. Dashboards and rules must not use it.</summary>
public sealed record ReportSource
{
    public required string AppVersion { get; init; }

    /// <summary>The scenario that sent the report, or <see langword="null"/> for a background report.</summary>
    public DemoScenario? Scenario { get; init; }
}
