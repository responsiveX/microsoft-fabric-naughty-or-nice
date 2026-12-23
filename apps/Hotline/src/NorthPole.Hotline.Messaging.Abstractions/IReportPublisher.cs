namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>Sends behaviour reports to the event stream that Fabric reads.</summary>
public interface IReportPublisher
{
    /// <summary>
    /// Sends the reports. Reports about the same child keep their order, because the child's ID
    /// is the partition key.
    /// </summary>
    Task Publish(IReadOnlyCollection<BehaviourReport> reports, CancellationToken cancellationToken);
}
