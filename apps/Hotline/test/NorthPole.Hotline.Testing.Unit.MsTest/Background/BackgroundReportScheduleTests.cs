using NorthPole.Hotline.Background;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Background;

[TestClass]
public class BackgroundReportScheduleTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 4, 0, 0, TimeSpan.Zero);
    private static readonly ReportDelayRange FixedRange = ReportDelayRange.FromMilliseconds(200, 200);

    [TestMethod]
    public void TakeDue_OnFirstCall_ReturnsZeroAndPlansOneDelayAhead()
    {
        // Arrange
        var subject = new BackgroundReportSchedule(new Random(1));

        // Act
        var count = subject.TakeDue(Start, FixedRange);

        // Assert
        count.ShouldBe(0);
        subject.TimeUntilNext(Start).ShouldBe(TimeSpan.FromMilliseconds(200));
    }

    [TestMethod]
    public void TakeDue_WhenNextReportIsDue_ReturnsOne()
    {
        // Arrange
        var subject = new BackgroundReportSchedule(new Random(1));
        subject.TakeDue(Start, FixedRange);

        // Act
        var count = subject.TakeDue(Start.AddMilliseconds(200), FixedRange);

        // Assert
        count.ShouldBe(1);
        subject.TimeUntilNext(Start.AddMilliseconds(200)).ShouldBe(TimeSpan.FromMilliseconds(200));
    }

    [TestMethod]
    public void TakeDue_WhenSeveralDelaysPassed_ReturnsEveryReportDue()
    {
        // Arrange
        var subject = new BackgroundReportSchedule(new Random(1));
        subject.TakeDue(Start, FixedRange);

        // Act
        var count = subject.TakeDue(Start.AddMilliseconds(1000), FixedRange);

        // Assert
        count.ShouldBe(5);
    }

    [TestMethod]
    public void TakeDue_WhenBacklogIsLongerThanMaximum_SendsOneAndStartsAgainFromNow()
    {
        // Arrange
        var subject = new BackgroundReportSchedule(new Random(1));
        subject.TakeDue(Start, FixedRange);
        var now = Start + TimeSpan.FromMinutes(10);

        // Act
        var count = subject.TakeDue(now, FixedRange);

        // Assert
        count.ShouldBe(1);
        subject.TimeUntilNext(now).ShouldBe(TimeSpan.FromMilliseconds(200));
    }

    [TestMethod]
    public void TakeDue_WhenDelayRangeChanges_PlansFromNowWithNewRange()
    {
        // Arrange
        var subject = new BackgroundReportSchedule(new Random(1));
        subject.TakeDue(Start, ReportDelayRange.FromMilliseconds(3_600_000, 3_600_000));
        var now = Start.AddSeconds(1);

        // Act
        var count = subject.TakeDue(now, FixedRange);

        // Assert
        count.ShouldBe(0);
        subject.TimeUntilNext(now).ShouldBe(TimeSpan.FromMilliseconds(200));
    }

    [TestMethod]
    public void TakeDue_AfterReset_PlansFromNow()
    {
        // Arrange
        var subject = new BackgroundReportSchedule(new Random(1));
        subject.TakeDue(Start, FixedRange);
        subject.Reset();
        var now = Start.AddSeconds(3);

        // Act
        var count = subject.TakeDue(now, FixedRange);

        // Assert
        count.ShouldBe(0);
        subject.TimeUntilNext(now).ShouldBe(TimeSpan.FromMilliseconds(200));
    }

    [TestMethod]
    public void TakeDue_OverOneMinute_AveragesTheRangeRate()
    {
        // Arrange
        var subject = new BackgroundReportSchedule(new Random(1));
        var range = ReportDelayRange.FromMilliseconds(100, 400);
        var total = 0;

        // Act
        for (var second = 0; second <= 60; second++)
        {
            total += subject.TakeDue(Start.AddSeconds(second), range);
        }

        // Assert
        total.ShouldBeInRange(220, 260);
    }
}
