using Azure.Core;
using Azure.Messaging.EventHubs;
using Azure.Messaging.EventHubs.Producer;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NorthPole.Hotline.Messaging.Abstractions;

namespace NorthPole.Hotline.Messaging.Azure.EventHubs;

/// <summary>
/// Sends behaviour reports to Event Hubs through a buffered producer. The producer groups the
/// reports into batches for each partition key, so callers don't build batches themselves.
/// </summary>
public sealed partial class EventHubsReportPublisher : IReportPublisher, IReportPublisherMetrics, IAsyncDisposable
{
    private readonly EventHubBufferedProducerClient _producer;
    private readonly ILogger<EventHubsReportPublisher> _logger;
    private long _sentEventCount;
    private long _failedEventCount;

    public EventHubsReportPublisher(
        IOptions<EventHubOptions> options,
        TokenCredential credential,
        ILogger<EventHubsReportPublisher> logger
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);
        ArgumentNullException.ThrowIfNull(logger);

        _logger = logger;
        _producer = new EventHubBufferedProducerClient(
            options.Value.FullyQualifiedNamespace,
            options.Value.Name,
            credential
        );

        // The buffered producer requires a failure handler before the first event is enqueued.
        _producer.SendEventBatchSucceededAsync += OnBatchSucceeded;
        _producer.SendEventBatchFailedAsync += OnBatchFailed;
    }

    /// <summary>Number of events that Event Hubs accepted since the app started.</summary>
    public long SentEventCount => Interlocked.Read(ref _sentEventCount);

    /// <summary>Number of events that the producer could not send since the app started.</summary>
    public long FailedEventCount => Interlocked.Read(ref _failedEventCount);

    public async Task Publish(IReadOnlyCollection<BehaviourReport> reports, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reports);

        foreach (var report in reports)
        {
            var eventData = new EventData(BehaviourReportSerializer.SerializeToUtf8Bytes(report))
            {
                ContentType = "application/json",
            };
            eventData.Properties["eventType"] = BehaviourReportSerializer.GetWireName(report.EventType);
            eventData.Properties["schemaVersion"] = report.SchemaVersion;

            // The child is the partition key, so the reports about one child stay in order.
            await _producer.EnqueueEventAsync(
                eventData,
                new EnqueueEventOptions { PartitionKey = report.Child.Id.ToString() },
                cancellationToken
            );
        }
    }

    /// <summary>Sends the events still in the buffer, then closes the connection.</summary>
    public async ValueTask DisposeAsync() => await _producer.CloseAsync(flush: true);

    private Task OnBatchSucceeded(SendEventBatchSucceededEventArgs e)
    {
        Interlocked.Add(ref _sentEventCount, e.EventBatch.Count);
        return Task.CompletedTask;
    }

    private Task OnBatchFailed(SendEventBatchFailedEventArgs e)
    {
        Interlocked.Add(ref _failedEventCount, e.EventBatch.Count);
        LogBatchFailed(_logger, e.Exception, e.EventBatch.Count, e.PartitionId);
        return Task.CompletedTask;
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to send {EventCount} behaviour reports to partition {PartitionId}"
    )]
    private static partial void LogBatchFailed(ILogger logger, Exception exception, int eventCount, string partitionId);
}
