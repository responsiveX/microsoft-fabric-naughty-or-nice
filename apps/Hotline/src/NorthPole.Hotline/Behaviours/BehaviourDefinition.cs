using NorthPole.Hotline.Messaging.Abstractions;

namespace NorthPole.Hotline.Behaviours;

/// <summary>A behaviour in the catalogue. The code fixes the event type and the severity.</summary>
public sealed record BehaviourDefinition(
    BehaviourCode Code,
    BehaviourEventType EventType,
    string Description,
    int Severity
);
