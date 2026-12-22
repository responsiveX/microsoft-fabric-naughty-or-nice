using NorthPole.Hotline.Children;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reporters;

namespace NorthPole.Hotline.Scenarios;

/// <summary>
/// Little Timmy changes lists two times: a parent's report moves him to the Naughty list, and a
/// teacher's report moves him back. Activator alerts on each change.
/// </summary>
public static class BubbleFlipPlan
{
    /// <param name="littleTimmyCityId">The city of Little Timmy's household, for the teacher's ID.</param>
    /// <param name="flipBackDelay">The time between the two reports.</param>
    public static IReadOnlyList<PlannedReport> Create(Guid littleTimmyCityId, TimeSpan flipBackDelay)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(flipBackDelay, TimeSpan.Zero);

        return
        [
            new PlannedReport(
                TimeSpan.Zero,
                FeaturedChildren.LittleTimmyId,
                ReporterFactory.CreateParent(FeaturedChildren.LittleTimmyHouseholdId, 1),
                BehaviourCode.HidTheRemote
            ),
            new PlannedReport(
                flipBackDelay,
                FeaturedChildren.LittleTimmyId,
                ReporterFactory.CreateTeacher(littleTimmyCityId, 1),
                BehaviourCode.SharedToys
            ),
        ];
    }
}
