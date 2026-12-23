using NorthPole.Hotline.Background;
using NorthPole.Hotline.Reports;

namespace NorthPole.Hotline.Web.Api.Reports;

/// <summary>
/// Sends background reports one random delay apart while they are enabled. A start, stop, or
/// rate change takes effect at once, also during a long delay.
/// </summary>
public sealed partial class BackgroundReportService : BackgroundService
{
    private readonly ReportDispatcher _dispatcher;
    private readonly BackgroundSettings _settings;
    private readonly BackgroundReportSchedule _schedule;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BackgroundReportService> _logger;

    public BackgroundReportService(
        ReportDispatcher dispatcher,
        BackgroundSettings settings,
        BackgroundReportSchedule schedule,
        TimeProvider timeProvider,
        ILogger<BackgroundReportService> logger
    )
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _dispatcher = dispatcher;
        _settings = settings;
        _schedule = schedule;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            // Get the change task first, so a change made after the settings are read still wakes the loop.
            var changed = _settings.WaitForChange();

            if (!_settings.IsEnabled)
            {
                _schedule.Reset();
                await changed.WaitAsync(stoppingToken);
                continue;
            }

            var count = _schedule.TakeDue(_timeProvider.GetUtcNow(), _settings.DelayRange);
            if (count > 0)
            {
                // A failed send loses those reports only, so one Event Hubs error does not stop
                // the reports for the rest of the recording.
                try
                {
                    await _dispatcher.DispatchBackgroundReports(count, stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogSendFailed(_logger, exception, count);
                }
            }

            await WaitForNextReportOrChange(changed, stoppingToken);
        }
    }

    private async Task WaitForNextReportOrChange(Task changed, CancellationToken stoppingToken)
    {
        var wait = _schedule.TimeUntilNext(_timeProvider.GetUtcNow());
        if (wait > TimeSpan.Zero)
        {
            using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            await Task.WhenAny(Task.Delay(wait, _timeProvider, delayCancellation.Token), changed);

            // Cancel the delay when the change came first, so its timer does not wait out a long delay.
            await delayCancellation.CancelAsync();
        }

        stoppingToken.ThrowIfCancellationRequested();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to send {BackgroundReportCount} background reports")]
    private static partial void LogSendFailed(ILogger logger, Exception exception, int backgroundReportCount);
}
