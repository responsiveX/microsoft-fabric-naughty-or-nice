using NorthPole.Hotline.Messaging.Abstractions;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Scoring;

/// <summary>
/// A test-only copy of the scoring rules that Fabric applies to behaviour reports when it
/// processes them in real time. The scenario tests use it to check
/// that the scenarios give the scores the story needs. It assumes that all reports fall on one
/// day and that sibling verification passes.
/// </summary>
internal static class ScoringOracle
{
    private const int FullWeightReports = 3;

    private static readonly Dictionary<ReporterType, decimal> TrustWeights =
        new()
        {
            [ReporterType.ScoutElf] = 1.00m,
            [ReporterType.Teacher] = 0.80m,
            [ReporterType.Parent] = 0.60m,
            [ReporterType.Grandparent] = 0.30m,
            [ReporterType.Sibling] = 0.15m,
            [ReporterType.Self] = 0.00m,
        };

    /// <summary>Returns the score after each report, in order.</summary>
    public static IReadOnlyList<decimal> Apply(
        decimal startingScore,
        IEnumerable<BehaviourReport> reports,
        bool applyDampening
    )
    {
        var reportsPerKey = new Dictionary<(string ReporterId, Guid ChildId), int>();
        var score = startingScore;
        var scores = new List<decimal>();

        foreach (var report in reports)
        {
            var key = (report.Reporter.Id, report.Child.Id);
            var position = reportsPerKey.GetValueOrDefault(key) + 1;
            reportsPerKey[key] = position;

            var direction = report.EventType == BehaviourEventType.GoodDeedReported ? 1m : -1m;
            var change = Math.Round(
                direction
                    * BasePoints(report.Behaviour.Severity)
                    * TrustWeights[report.Reporter.Type]
                    * DampeningFactor(position, applyDampening),
                2,
                MidpointRounding.AwayFromZero
            );

            score = Math.Clamp(score + change, 0m, 100m);
            scores.Add(score);
        }

        return scores;
    }

    private static decimal BasePoints(int severity) => 1m * (1 << (severity - 1));

    private static decimal DampeningFactor(int position, bool applyDampening)
    {
        var factor = 1m;
        if (applyDampening)
        {
            for (var extra = position - FullWeightReports; extra > 0; extra--)
            {
                factor *= 0.5m;
            }
        }

        return factor;
    }
}
