using NorthPole.Hotline.Children;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reporters;

namespace NorthPole.Hotline.Scenarios;

/// <summary>
/// Hamish sends naughty reports about his sister Tilly. The reports pass sibling verification,
/// and spam dampening is what keeps Tilly on the Nice list.
/// </summary>
public static class SiblingSpreePlan
{
    /// <summary>
    /// The behaviours in send order, repeated: severities 1, 2, 1, 3, 2. A fixed cycle gives the
    /// same score on every run, so the presenters can rely on the numbers.
    /// </summary>
    public static IReadOnlyList<BehaviourCode> BehaviourCycle { get; } =
    [
        BehaviourCode.LookedAtMeFunny,
        BehaviourCode.TouchedMyStuff,
        BehaviourCode.LookedAtMeFunny,
        BehaviourCode.BrokeMyFavouriteToy,
        BehaviourCode.TouchedMyStuff,
    ];

    /// <summary>Spreads the reports evenly over the duration. The first report is due at once.</summary>
    public static IReadOnlyList<PlannedReport> Create(int reportCount, TimeSpan duration)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(reportCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(duration, TimeSpan.Zero);

        var hamish = ReporterFactory.CreateSibling(FeaturedChildren.HamishId);

        return Enumerable
            .Range(0, reportCount)
            .Select(index => new PlannedReport(
                TimeSpan.FromTicks(duration.Ticks * index / reportCount),
                FeaturedChildren.TillyId,
                hamish,
                BehaviourCycle[index % BehaviourCycle.Count]
            ))
            .ToArray();
    }
}
