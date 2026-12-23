using Microsoft.Extensions.Time.Testing;
using NorthPole.Hotline.Behaviours;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reports;
using NorthPole.Hotline.Scenarios;
using NorthPole.Hotline.Testing.Unit.MsTest.Scoring;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Scenarios;

[TestClass]
public class SiblingSpreePlanTests
{
    private const decimal TillyStartingScore = 88.00m;
    private static readonly TimeSpan Duration = TimeSpan.FromMinutes(20);

    [TestMethod]
    public void Create_WithDefaults_Plans214ReportsSpreadEvenlyOverTwentyMinutes()
    {
        // Arrange
        // Act
        var plan = SiblingSpreePlan.Create(214, Duration);

        // Assert
        plan.Count.ShouldBe(214);
        plan[0].Offset.ShouldBe(TimeSpan.Zero);
        plan[^1].Offset.ShouldBeLessThan(Duration);
        plan.Zip(plan.Skip(1), (earlier, later) => later.Offset - earlier.Offset)
            .ShouldAllBe(gap => gap > TimeSpan.FromSeconds(5.5) && gap < TimeSpan.FromSeconds(5.7));
    }

    [TestMethod]
    public void Create_WithDefaults_HamishReportsAboutTilly()
    {
        // Arrange
        // Act
        var plan = SiblingSpreePlan.Create(214, Duration);

        // Assert
        plan.ShouldAllBe(report =>
            report.ChildId == FeaturedChildren.TillyId
            && report.Reporter.Type == ReporterType.Sibling
            && report.Reporter.ChildId == FeaturedChildren.HamishId);
    }

    [TestMethod]
    public void Create_WithDefaults_RepeatsSeverityCycle()
    {
        // Arrange
        // Act
        var plan = SiblingSpreePlan.Create(214, Duration);

        // Assert
        plan.Take(10)
            .Select(report => BehaviourCatalogue.Get(report.BehaviourCode).Severity)
            .ShouldBe([1, 2, 1, 3, 2, 1, 2, 1, 3, 2]);
    }

    [TestMethod]
    public void Create_WhenScoredWithTrustWeightOnly_LeavesTillyAt2380()
    {
        // Arrange
        var reports = CreateReports(SiblingSpreePlan.Create(214, Duration));

        // Act
        var scores = ScoringOracle.Apply(TillyStartingScore, reports, applyDampening: false);

        // Assert
        scores[^1].ShouldBe(23.80m);
    }

    [TestMethod]
    public void Create_WhenScoredWithSpamDampening_LeavesTillyAt8697()
    {
        // Arrange
        var reports = CreateReports(SiblingSpreePlan.Create(214, Duration));

        // Act
        var scores = ScoringOracle.Apply(TillyStartingScore, reports, applyDampening: true);

        // Assert
        scores[^1].ShouldBe(86.97m);
    }

    private static BehaviourReport[] CreateReports(IEnumerable<PlannedReport> plan)
    {
        var factory = new BehaviourReportFactory(new FakeTimeProvider(), "AU");

        return plan
            .Select(planned => factory.Create(planned.ChildId, planned.Reporter, planned.BehaviourCode, DemoScenario.SiblingSpree))
            .ToArray();
    }
}
