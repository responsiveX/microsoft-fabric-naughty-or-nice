namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>The child that a behaviour report is about.</summary>
public sealed record ReportedChild
{
    /// <summary>A <c>ChildId</c> from the registry's <c>Child</c> table.</summary>
    public required Guid Id { get; init; }
}
