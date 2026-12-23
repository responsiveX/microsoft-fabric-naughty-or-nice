using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reports;
using NorthPole.Hotline.Scenarios;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Scenarios;

[TestClass]
public class ScenarioLauncherTests
{
    private static readonly Guid TimmyCityId = Guid.Parse("11111111-1111-4111-8111-111111111111");

    [TestMethod]
    public async Task Start_ForBubbleFlip_UsesLittleTimmysCityForTeacher()
    {
        // Arrange
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 4, 0, 0, TimeSpan.Zero));
        var runner = new ScenarioRunner(new BehaviourReportFactory(time, "AU"), time);
        var subject = CreateSubject(runner, RegistryWithLittleTimmy());

        // Act
        var result = await subject.Start(DemoScenario.BubbleFlip, CancellationToken.None);
        time.Advance(TimeSpan.FromMinutes(2));
        var reports = runner.TakeDueReports();

        // Assert
        result.ShouldBe(ScenarioStartResult.Started);
        reports[1].Reporter.Id.ShouldBe($"TCH-{TimmyCityId}-1");
    }

    [TestMethod]
    public async Task Start_ForBubbleFlipWhenLittleTimmyIsNotInRegistry_ReturnsFeaturedChildNotFound()
    {
        // Arrange
        var subject = CreateSubject(CreateRunner(), Mock.Of<IChildRegistry>());

        // Act
        var result = await subject.Start(DemoScenario.BubbleFlip, CancellationToken.None);

        // Assert
        result.ShouldBe(ScenarioStartResult.FeaturedChildNotFound);
    }

    [TestMethod]
    public async Task Start_ForSiblingSpree_UsesConfiguredReportCount()
    {
        // Arrange
        var runner = CreateRunner();
        var subject = CreateSubject(runner, Mock.Of<IChildRegistry>());

        // Act
        await subject.Start(DemoScenario.SiblingSpree, CancellationToken.None);

        // Assert
        runner.GetProgress().Single().ReportCount.ShouldBe(214);
    }

    [TestMethod]
    public async Task Start_WhenSameScenarioIsInProgress_ReturnsAlreadyInProgress()
    {
        // Arrange
        var subject = CreateSubject(CreateRunner(), Mock.Of<IChildRegistry>());
        await subject.Start(DemoScenario.SiblingSpree, CancellationToken.None);

        // Act
        var result = await subject.Start(DemoScenario.SiblingSpree, CancellationToken.None);

        // Assert
        result.ShouldBe(ScenarioStartResult.AlreadyInProgress);
    }

    private static IChildRegistry RegistryWithLittleTimmy()
    {
        var registry = new Mock<IChildRegistry>();
        registry
            .Setup(r => r.GetChild(FeaturedChildren.LittleTimmyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RegistryChild(FeaturedChildren.LittleTimmyId, FeaturedChildren.LittleTimmyHouseholdId, TimmyCityId));
        return registry.Object;
    }

    private static ScenarioRunner CreateRunner()
    {
        var time = new FakeTimeProvider();
        return new ScenarioRunner(new BehaviourReportFactory(time, "AU"), time);
    }

    private static ScenarioLauncher CreateSubject(ScenarioRunner runner, IChildRegistry registry) =>
        new(runner, registry, Options.Create(new HotlineOptions { CountryCode = "AU" }));
}
