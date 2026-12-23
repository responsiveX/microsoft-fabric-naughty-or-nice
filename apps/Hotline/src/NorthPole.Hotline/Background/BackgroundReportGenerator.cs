using System.Diagnostics;
using NorthPole.Hotline.Behaviours;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reporters;
using NorthPole.Hotline.Reports;

namespace NorthPole.Hotline.Background;

/// <summary>Creates the steady flow of background reports that keeps the dashboard moving.</summary>
public sealed class BackgroundReportGenerator
{
    /// <summary>The share of background reports from each reporter type.</summary>
    public static IReadOnlyList<(ReporterType Type, double Share)> ReporterTypeShares { get; } =
    [
        (ReporterType.Parent, 0.35),
        (ReporterType.Teacher, 0.20),
        (ReporterType.Grandparent, 0.15),
        (ReporterType.Sibling, 0.15),
        (ReporterType.ScoutElf, 0.10),
        (ReporterType.Self, 0.05),
    ];

    private readonly BehaviourReportFactory _reportFactory;
    private readonly Random _random;

    public BackgroundReportGenerator(BehaviourReportFactory reportFactory, Random random)
    {
        ArgumentNullException.ThrowIfNull(reportFactory);
        ArgumentNullException.ThrowIfNull(random);

        _reportFactory = reportFactory;
        _random = random;
    }

    /// <summary>Creates reports about random children in the pool.</summary>
    /// <param name="pool">The children to report on.</param>
    /// <param name="count">The number of reports. An empty pool gives no reports.</param>
    /// <param name="goodDeedShare">The share of reports that are good, from 0 to 1.</param>
    /// <param name="invalidSiblingShare">The share of sibling reports sent by a child from another household.</param>
    public IReadOnlyList<BehaviourReport> Generate(
        ChildPool pool,
        int count,
        double goodDeedShare,
        double invalidSiblingShare
    )
    {
        ArgumentNullException.ThrowIfNull(pool);

        if (count <= 0 || pool.Count == 0)
        {
            return [];
        }

        var reports = new List<BehaviourReport>(count);
        for (var index = 0; index < count; index++)
        {
            var child = pool.PickChild(_random);
            var reporter = PickReporter(pool, child, invalidSiblingShare);
            var behaviours = _random.NextDouble() < goodDeedShare
                ? BehaviourCatalogue.GoodDeeds
                : BehaviourCatalogue.NaughtyDeeds;
            var behaviour = behaviours[_random.Next(behaviours.Count)];

            reports.Add(_reportFactory.Create(child.Id, reporter, behaviour.Code));
        }

        return reports;
    }

    private Reporter PickReporter(ChildPool pool, RegistryChild child, double invalidSiblingShare)
    {
        var type = PickReporterType(includeSibling: true);

        if (type == ReporterType.Sibling)
        {
            var sibling = pool.PickSibling(child, _random);
            if (sibling is not null)
            {
                var reporterChild = _random.NextDouble() < invalidSiblingShare
                    ? pool.PickChildFromAnotherHousehold(child, _random) ?? sibling
                    : sibling;

                return ReporterFactory.CreateSibling(reporterChild.Id);
            }

            // An only child has no sibling to report on them.
            type = PickReporterType(includeSibling: false);
        }

        return type switch
        {
            ReporterType.ScoutElf => ReporterFactory.CreateScoutElf(
                child.CityId,
                _random.Next(1, ReporterFactory.ScoutElvesPerCity + 1)
            ),
            ReporterType.Teacher => ReporterFactory.CreateTeacher(
                child.CityId,
                _random.Next(1, ReporterFactory.TeachersPerCity + 1)
            ),
            ReporterType.Parent => ReporterFactory.CreateParent(
                child.HouseholdId,
                _random.Next(1, ReporterFactory.ParentsPerHousehold + 1)
            ),
            ReporterType.Grandparent => ReporterFactory.CreateGrandparent(
                child.HouseholdId,
                _random.Next(1, ReporterFactory.GrandparentsPerHousehold + 1)
            ),
            ReporterType.Self => ReporterFactory.CreateSelf(child.Id),
            _ => throw new UnreachableException($"Reporter type {type} has no reporter."),
        };
    }

    private ReporterType PickReporterType(bool includeSibling)
    {
        var candidates = includeSibling
            ? ReporterTypeShares
            : ReporterTypeShares.Where(entry => entry.Type != ReporterType.Sibling).ToArray();

        var roll = _random.NextDouble() * candidates.Sum(entry => entry.Share);
        foreach (var (type, share) in candidates)
        {
            roll -= share;
            if (roll < 0)
            {
                return type;
            }
        }

        // Floating-point rounding can leave a tiny remainder after the last entry.
        return candidates[^1].Type;
    }
}
