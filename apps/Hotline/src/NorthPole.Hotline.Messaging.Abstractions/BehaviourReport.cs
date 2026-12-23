namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>One behaviour report, as the North Pole Hotline sends it to Event Hubs.</summary>
public sealed record BehaviourReport
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>Unique ID of the event. Fabric uses it to remove duplicates.</summary>
    public required Guid EventId { get; init; }

    public required BehaviourEventType EventType { get; init; }

    /// <summary>When the reporter sent the report.</summary>
    public required DateTimeOffset Reported { get; init; }

    /// <summary>ISO 3166-1 alpha-2 code, for example <c>AU</c>.</summary>
    public required string CountryCode { get; init; }

    public required ReportedChild Child { get; init; }

    public required Reporter Reporter { get; init; }

    public required ReportedBehaviour Behaviour { get; init; }

    public required ReportSource Source { get; init; }
}
