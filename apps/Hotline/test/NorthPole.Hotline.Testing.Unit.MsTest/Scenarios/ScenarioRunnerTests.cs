using Microsoft.Extensions.Time.Testing;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reports;
using NorthPole.Hotline.Scenarios;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Scenarios;

[TestClass]
public class ScenarioRunnerTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 4, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void TakeDueReports_OneMinuteAfterStart_ReleasesOnlyReportsDueByThen()
    {
        // Arrange
        var time = new FakeTimeProvider(Start);
        var subject = CreateSubject(time);
        subject.Start(DemoScenario.SiblingSpree, SiblingSpreePlan.Create(20, TimeSpan.FromMinutes(20)));
        time.Advance(TimeSpan.FromMinutes(1));

        // Act
        var reports = subject.TakeDueReports();

        // Assert
        reports.Count.ShouldBe(2);
    }

    [TestMethod]
    public void TakeDueReports_AfterScenarioDuration_ReleasesEveryReportOnce()
    {
        // Arrange
        var time = new FakeTimeProvider(Start);
        var subject = CreateSubject(time);
        subject.Start(DemoScenario.SiblingSpree, SiblingSpreePlan.Create(214, TimeSpan.FromMinutes(20)));
        var released = new List<BehaviourReport>();

        // Act
        for (var tick = 0; tick < 300; tick++)
        {
            released.AddRange(subject.TakeDueReports());
            time.Advance(TimeSpan.FromSeconds(5));
        }

        // Assert
        released.Count.ShouldBe(214);
        subject.GetProgress().Single().IsComplete.ShouldBeTrue();
    }

    [TestMethod]
    public void TakeDueReports_ForScenarioReport_SetsScenarioAndCurrentTime()
    {
        // Arrange
        var time = new FakeTimeProvider(Start);
        var subject = CreateSubject(time);
        subject.Start(DemoScenario.BubbleFlip, BubbleFlipPlan.Create(Guid.NewGuid(), TimeSpan.FromMinutes(2)));

        // Act
        var report = subject.TakeDueReports().Single();

        // Assert
        report.Source.Scenario.ShouldBe(DemoScenario.BubbleFlip);
        report.Reported.ShouldBe(Start);
    }

    [TestMethod]
    public void Start_WhenSameScenarioIsInProgress_ReturnsFalse()
    {
        // Arrange
        var subject = CreateSubject(new FakeTimeProvider(Start));
        subject.Start(DemoScenario.BubbleFlip, BubbleFlipPlan.Create(Guid.NewGuid(), TimeSpan.FromMinutes(2)));

        // Act
        var started = subject.Start(DemoScenario.BubbleFlip, BubbleFlipPlan.Create(Guid.NewGuid(), TimeSpan.FromMinutes(2)));

        // Assert
        started.ShouldBeFalse();
    }

    [TestMethod]
    public void Start_WhenSameScenarioIsComplete_ReturnsTrue()
    {
        // Arrange
        var time = new FakeTimeProvider(Start);
        var subject = CreateSubject(time);
        subject.Start(DemoScenario.BubbleFlip, BubbleFlipPlan.Create(Guid.NewGuid(), TimeSpan.FromMinutes(2)));
        time.Advance(TimeSpan.FromMinutes(2));
        subject.TakeDueReports();

        // Act
        var started = subject.Start(DemoScenario.BubbleFlip, BubbleFlipPlan.Create(Guid.NewGuid(), TimeSpan.FromMinutes(2)));

        // Assert
        started.ShouldBeTrue();
    }

    [TestMethod]
    public void Stop_WhenScenarioIsInProgress_StopsFurtherReports()
    {
        // Arrange
        var time = new FakeTimeProvider(Start);
        var subject = CreateSubject(time);
        subject.Start(DemoScenario.BubbleFlip, BubbleFlipPlan.Create(Guid.NewGuid(), TimeSpan.FromMinutes(2)));
        subject.TakeDueReports();

        // Act
        var stopped = subject.Stop(DemoScenario.BubbleFlip);
        time.Advance(TimeSpan.FromMinutes(5));

        // Assert
        stopped.ShouldBeTrue();
        subject.TakeDueReports().ShouldBeEmpty();
        subject.GetProgress().ShouldBeEmpty();
    }

    [TestMethod]
    public void Stop_WhenScenarioWasNotStarted_ReturnsFalse()
    {
        // Arrange
        var subject = CreateSubject(new FakeTimeProvider(Start));

        // Act
        var stopped = subject.Stop(DemoScenario.SiblingSpree);

        // Assert
        stopped.ShouldBeFalse();
    }

    private static ScenarioRunner CreateSubject(FakeTimeProvider time) =>
        new(new BehaviourReportFactory(time, "AU"), time);
}
