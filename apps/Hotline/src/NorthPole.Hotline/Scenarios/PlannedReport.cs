using NorthPole.Hotline.Messaging.Abstractions;

namespace NorthPole.Hotline.Scenarios;

/// <summary>A report that a scenario sends at a fixed time after it starts.</summary>
/// <param name="Offset">Time after the scenario starts when the report is due.</param>
public sealed record PlannedReport(
    TimeSpan Offset,
    Guid ChildId,
    Reporter Reporter,
    BehaviourCode BehaviourCode
);
