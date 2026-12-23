namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>The person who sent a behaviour report.</summary>
public sealed record Reporter
{
    public required ReporterType Type { get; init; }

    /// <summary>The reporter ID, for example <c>PAR-{HouseholdId}-1</c>.</summary>
    public required string Id { get; init; }

    /// <summary>
    /// The reporter's own <c>ChildId</c> for <see cref="ReporterType.Sibling"/> and
    /// <see cref="ReporterType.Self"/> reporters. <see langword="null"/> for the other types.
    /// </summary>
    public Guid? ChildId { get; init; }
}
