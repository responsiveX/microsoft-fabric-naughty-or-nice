using NorthPole.Hotline.Background;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Background;

[TestClass]
public class ReportDelayRangeTests
{
    [TestMethod]
    [DataRow(0, 100, DisplayName = "Zero minimum")]
    [DataRow(100, 3_600_001, DisplayName = "Maximum above one hour")]
    [DataRow(500, 100, DisplayName = "Minimum above maximum")]
    public void FromMilliseconds_WhenRangeIsInvalid_Throws(int minDelayMilliseconds, int maxDelayMilliseconds)
    {
        // Act
        var act = () => ReportDelayRange.FromMilliseconds(minDelayMilliseconds, maxDelayMilliseconds);

        // Assert
        Should.Throw<ArgumentOutOfRangeException>(act);
    }

    [TestMethod]
    public void AverageEventsPerSecond_WhenAverageDelayIs250Milliseconds_IsFour()
    {
        // Arrange
        var subject = ReportDelayRange.FromMilliseconds(100, 400);

        // Act
        var rate = subject.AverageEventsPerSecond;

        // Assert
        rate.ShouldBe(4, tolerance: 0.000001);
    }

    [TestMethod]
    public void NextDelay_WhenCalledManyTimes_StaysInsideRange()
    {
        // Arrange
        var subject = ReportDelayRange.FromMilliseconds(100, 400);
        var random = new Random(1);

        // Act
        var delays = Enumerable.Range(0, 1000).Select(_ => subject.NextDelay(random)).ToArray();

        // Assert
        delays.ShouldAllBe(delay => delay >= subject.MinDelay && delay <= subject.MaxDelay);
    }

    [TestMethod]
    public void NextDelay_WhenMinimumEqualsMaximum_ReturnsThatDelay()
    {
        // Arrange
        var subject = ReportDelayRange.FromMilliseconds(250, 250);

        // Act
        var delay = subject.NextDelay(new Random(1));

        // Assert
        delay.ShouldBe(TimeSpan.FromMilliseconds(250));
    }
}
