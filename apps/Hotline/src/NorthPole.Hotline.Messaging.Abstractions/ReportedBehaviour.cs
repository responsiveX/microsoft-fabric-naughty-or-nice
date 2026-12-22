namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>What the child did, and how much it counts.</summary>
public sealed record ReportedBehaviour
{
    public required BehaviourCode Code { get; init; }

    public required string Description { get; init; }

    /// <summary>1 (trivial) to 5 (exceptional). Each step doubles the base points.</summary>
    public required int Severity { get; init; }
}
