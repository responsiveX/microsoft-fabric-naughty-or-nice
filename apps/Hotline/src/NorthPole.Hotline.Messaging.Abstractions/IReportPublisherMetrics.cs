namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>Counts of the reports the publisher handled since the app started.</summary>
public interface IReportPublisherMetrics
{
    /// <summary>Reports that the event stream accepted.</summary>
    long SentEventCount { get; }

    /// <summary>Reports that could not be sent.</summary>
    long FailedEventCount { get; }
}
