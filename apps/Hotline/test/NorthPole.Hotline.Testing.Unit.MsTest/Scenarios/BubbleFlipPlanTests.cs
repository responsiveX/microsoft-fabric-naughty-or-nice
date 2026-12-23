using Microsoft.Extensions.Time.Testing;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reports;
using NorthPole.Hotline.Scenarios;
using NorthPole.Hotline.Testing.Unit.MsTest.Scoring;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Scenarios;

[TestClass]
public class BubbleFlipPlanTests
{
    private static readonly Guid CityId = Guid.Parse("11111111-1111-4111-8111-111111111111");

    [TestMethod]
    public void Create_WithTwoMinuteDelay_PlansParentReportThenTeacherReportTwoMinutesLater()
    {
        // Arrange
        // Act
        var plan = BubbleFlipPlan.Create(CityId, TimeSpan.FromMinutes(2));

        // Assert
        plan.Count.ShouldBe(2);
        plan.ShouldAllBe(report => report.ChildId == FeaturedChildren.LittleTimmyId);
        plan[0].Offset.ShouldBe(TimeSpan.Zero);
        plan[0].Reporter.Id.ShouldBe($"PAR-{FeaturedChildren.LittleTimmyHouseholdId}-1");
        plan[0].BehaviourCode.ShouldBe(BehaviourCode.HidTheRemote);
        plan[1].Offset.ShouldBe(TimeSpan.FromMinutes(2));
        plan[1].Reporter.Id.ShouldBe($"TCH-{CityId}-1");
        plan[1].BehaviourCode.ShouldBe(BehaviourCode.SharedToys);
    }

    [TestMethod]
    public void Create_WhenScored_MovesLittleTimmyTo4990ThenTo5150()
    {
        // Arrange
        var factory = new BehaviourReportFactory(new FakeTimeProvider(), "AU");
        var reports = BubbleFlipPlan
            .Create(CityId, TimeSpan.FromMinutes(2))
            .Select(planned => factory.Create(planned.ChildId, planned.Reporter, planned.BehaviourCode, DemoScenario.BubbleFlip));

        // Act
        var scores = ScoringOracle.Apply(50.50m, reports, applyDampening: true);

        // Assert
        scores.ShouldBe([49.90m, 51.50m]);
    }
}
