using NorthPole.Hotline.Reports;

namespace NorthPole.Hotline.Web.Api.Reports;

/// <summary>Every 5 seconds: sends the scenario reports that are due.</summary>
public sealed partial class ScenarioReportService : BackgroundService
{
    /// <summary>The time between two sends.</summary>
    public static readonly TimeSpan SendInterval = TimeSpan.FromSeconds(5);

    private readonly ReportDispatcher _dispatcher;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ScenarioReportService> _logger;

    public ScenarioReportService(ReportDispatcher dispatcher, TimeProvider timeProvider, ILogger<ScenarioReportService> logger)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _dispatcher = dispatcher;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SendInterval, _timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            // A failed send loses that tick's reports only. The next tick sends again, so one
            // Event Hubs error does not stop the reports for the rest of the recording.
            try
            {
                await _dispatcher.DispatchScenarioReports(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogSendFailed(_logger, exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to send the scenario reports for this interval")]
    private static partial void LogSendFailed(ILogger logger, Exception exception);
}
