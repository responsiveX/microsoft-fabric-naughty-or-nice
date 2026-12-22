using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NorthPole.Hotline.Background;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Scenarios;

namespace NorthPole.Hotline.Reports;

/// <summary>Creates and sends the background reports and the scenario reports that are due.</summary>
public sealed partial class ReportDispatcher
{
    private readonly BackgroundReportGenerator _generator;
    private readonly ChildPoolState _poolState;
    private readonly ScenarioRunner _scenarioRunner;
    private readonly IReportPublisher _publisher;
    private readonly HotlineOptions _options;
    private readonly ILogger<ReportDispatcher> _logger;

    public ReportDispatcher(
        BackgroundReportGenerator generator,
        ChildPoolState poolState,
        ScenarioRunner scenarioRunner,
        IReportPublisher publisher,
        IOptions<HotlineOptions> options,
        ILogger<ReportDispatcher> logger
    )
    {
        ArgumentNullException.ThrowIfNull(generator);
        ArgumentNullException.ThrowIfNull(poolState);
        ArgumentNullException.ThrowIfNull(scenarioRunner);
        ArgumentNullException.ThrowIfNull(publisher);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);

        _generator = generator;
        _poolState = poolState;
        _scenarioRunner = scenarioRunner;
        _publisher = publisher;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>Creates and sends background reports about random children in the pool.</summary>
    /// <returns>The number of reports sent. An empty pool sends none.</returns>
    public async Task<int> DispatchBackgroundReports(int count, CancellationToken cancellationToken)
    {
        var reports = _generator.Generate(
            _poolState.Pool,
            count,
            _options.GoodDeedShare,
            _options.InvalidSiblingShare
        );

        if (reports.Count > 0)
        {
            await _publisher.Publish(reports, cancellationToken);
        }

        LogBackgroundDispatched(_logger, reports.Count, _poolState.Pool.Count);
        return reports.Count;
    }

    /// <summary>Sends the scenario reports that are due.</summary>
    /// <returns>The number of reports sent.</returns>
    public async Task<int> DispatchScenarioReports(CancellationToken cancellationToken)
    {
        var reports = _scenarioRunner.TakeDueReports();
        if (reports.Count == 0)
        {
            return 0;
        }

        await _publisher.Publish(reports, cancellationToken);

        LogScenarioDispatched(_logger, reports.Count);
        return reports.Count;
    }

    [LoggerMessage(
        Level = LogLevel.Debug,
        Message = "Sent {BackgroundReportCount} background reports from a pool of {ChildCount} children"
    )]
    private static partial void LogBackgroundDispatched(ILogger logger, int backgroundReportCount, int childCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Sent {ScenarioReportCount} scenario reports")]
    private static partial void LogScenarioDispatched(ILogger logger, int scenarioReportCount);
}
