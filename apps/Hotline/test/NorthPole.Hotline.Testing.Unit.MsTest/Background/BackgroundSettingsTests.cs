using NorthPole.Hotline.Background;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Background;

[TestClass]
public class BackgroundSettingsTests
{
    private static readonly ReportDelayRange DefaultRange = ReportDelayRange.FromMilliseconds(150, 500);

    [TestMethod]
    public void Stop_WhenEnabled_DisablesAndKeepsDelayRange()
    {
        // Arrange
        var subject = new BackgroundSettings(true, DefaultRange);

        // Act
        subject.Stop();

        // Assert
        subject.IsEnabled.ShouldBeFalse();
        subject.DelayRange.ShouldBe(DefaultRange);
    }

    [TestMethod]
    public void Start_WhenDisabled_Enables()
    {
        // Arrange
        var subject = new BackgroundSettings(false, DefaultRange);

        // Act
        subject.Start();

        // Assert
        subject.IsEnabled.ShouldBeTrue();
    }

    [TestMethod]
    public void SetDelayRange_WhenCalled_KeepsEnabled()
    {
        // Arrange
        var subject = new BackgroundSettings(true, DefaultRange);
        var newRange = ReportDelayRange.FromMilliseconds(10, 20);

        // Act
        subject.SetDelayRange(newRange);

        // Assert
        subject.IsEnabled.ShouldBeTrue();
        subject.DelayRange.ShouldBe(newRange);
    }

    [TestMethod]
    public void WaitForChange_WhenSettingsChange_Completes()
    {
        // Arrange
        var subject = new BackgroundSettings(true, DefaultRange);
        var changed = subject.WaitForChange();

        // Act
        subject.Stop();

        // Assert
        changed.IsCompleted.ShouldBeTrue();
    }

    [TestMethod]
    public void WaitForChange_AfterChange_ReturnsTaskForNextChange()
    {
        // Arrange
        var subject = new BackgroundSettings(true, DefaultRange);
        subject.Stop();

        // Act
        var changed = subject.WaitForChange();

        // Assert
        changed.IsCompleted.ShouldBeFalse();
    }
}
