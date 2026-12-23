using Microsoft.Extensions.Time.Testing;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reporters;
using NorthPole.Hotline.Reports;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Reports;

[TestClass]
public class BehaviourReportFactoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 4, 12, 9, 512, TimeSpan.Zero);

    [TestMethod]
    public void Create_ForBehaviourCode_TakesEventTypeDescriptionAndSeverityFromCatalogue()
    {
        // Arrange
        var subject = new BehaviourReportFactory(new FakeTimeProvider(Now), "AU");

        // Act
        var report = subject.Create(Guid.NewGuid(), ReporterFactory.CreateSelf(Guid.NewGuid()), BehaviourCode.BrokeWindow);

        // Assert
        report.EventType.ShouldBe(BehaviourEventType.NaughtyDeedReported);
        report.Behaviour.ShouldBe(new ReportedBehaviour
        {
            Code = BehaviourCode.BrokeWindow,
            Description = "Broke a window and hid the ball",
            Severity = 4,
        });
    }

    [TestMethod]
    public void Create_ForAnyReport_StampsCurrentTimeCountryAndSchemaVersion()
    {
        // Arrange
        var subject = new BehaviourReportFactory(new FakeTimeProvider(Now), "AU");

        // Act
        var report = subject.Create(Guid.NewGuid(), ReporterFactory.CreateSelf(Guid.NewGuid()), BehaviourCode.SharedToys);

        // Assert
        report.Reported.ShouldBe(Now);
        report.CountryCode.ShouldBe("AU");
        report.SchemaVersion.ShouldBe(1);
        report.Source.Scenario.ShouldBeNull();
    }

    [TestMethod]
    public void Create_ForTwoReports_GivesEachAUniqueEventId()
    {
        // Arrange
        var subject = new BehaviourReportFactory(new FakeTimeProvider(Now), "AU");
        var reporter = ReporterFactory.CreateSelf(Guid.NewGuid());

        // Act
        var first = subject.Create(Guid.NewGuid(), reporter, BehaviourCode.SharedToys);
        var second = subject.Create(Guid.NewGuid(), reporter, BehaviourCode.SharedToys);

        // Assert
        first.EventId.ShouldNotBe(second.EventId);
    }

    [TestMethod]
    public void AppVersion_ForThisAssembly_HasNoSourceRevision()
    {
        // Arrange
        // Act
        var version = BehaviourReportFactory.AppVersion;

        // Assert
        version.ShouldNotContain("+");
        Version.TryParse(version, out _).ShouldBeTrue(version);
    }

    [TestMethod]
    public void Constructor_WhenCountryCodeIsEmpty_ThrowsArgumentException()
    {
        // Arrange
        // Act
        var act = () => new BehaviourReportFactory(new FakeTimeProvider(Now), "");

        // Assert
        Should.Throw<ArgumentException>(act);
    }
}
