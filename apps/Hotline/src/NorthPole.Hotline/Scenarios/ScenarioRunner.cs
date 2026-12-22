using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reports;

namespace NorthPole.Hotline.Scenarios;

/// <summary>
/// Keeps the scenarios in progress and releases their reports when they are due. The state is in
/// memory, so the app must run as one instance, and a restart stops every scenario.
/// </summary>
public sealed class ScenarioRunner
{
    private readonly Lock _lock = new();
    private readonly Dictionary<DemoScenario, ScenarioRun> _runs = [];
    private readonly BehaviourReportFactory _reportFactory;
    private readonly TimeProvider _timeProvider;

    public ScenarioRunner(BehaviourReportFactory reportFactory, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(reportFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _reportFactory = reportFactory;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Starts the scenario now. Returns <see langword="false"/> and changes nothing when the same
    /// scenario is still in progress. A finished scenario can start again.
    /// </summary>
    public bool Start(DemoScenario scenario, IReadOnlyList<PlannedReport> plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        lock (_lock)
        {
            if (_runs.TryGetValue(scenario, out var run) && !run.IsComplete)
            {
                return false;
            }

            _runs[scenario] = new ScenarioRun(plan, _timeProvider.GetUtcNow());
            return true;
        }
    }

    /// <summary>
    /// Stops the scenario. Returns <see langword="false"/> when it was not started. Reports that
    /// were already sent stay sent.
    /// </summary>
    public bool Stop(DemoScenario scenario)
    {
        lock (_lock)
        {
            return _runs.Remove(scenario);
        }
    }

    /// <summary>Creates the reports that are now due and marks them as sent.</summary>
    public IReadOnlyList<BehaviourReport> TakeDueReports()
    {
        lock (_lock)
        {
            var now = _timeProvider.GetUtcNow();
            var reports = new List<BehaviourReport>();

            foreach (var (scenario, run) in _runs)
            {
                var elapsed = now - run.Started;
                while (!run.IsComplete && run.Plan[run.NextIndex].Offset <= elapsed)
                {
                    var planned = run.Plan[run.NextIndex];
                    reports.Add(_reportFactory.Create(
                        planned.ChildId,
                        planned.Reporter,
                        planned.BehaviourCode,
                        scenario
                    ));
                    run.NextIndex++;
                }
            }

            return reports;
        }
    }

    /// <summary>Returns the progress of every scenario that was started and not stopped.</summary>
    public IReadOnlyList<ScenarioProgress> GetProgress()
    {
        lock (_lock)
        {
            return _runs
                .Select(entry => new ScenarioProgress(
                    entry.Key,
                    entry.Value.Started,
                    entry.Value.NextIndex,
                    entry.Value.Plan.Count
                ))
                .ToArray();
        }
    }

    private sealed class ScenarioRun(IReadOnlyList<PlannedReport> plan, DateTimeOffset started)
    {
        public IReadOnlyList<PlannedReport> Plan { get; } = plan;

        public DateTimeOffset Started { get; } = started;

        public int NextIndex { get; set; }

        public bool IsComplete => NextIndex >= Plan.Count;
    }
}
