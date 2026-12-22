using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NorthPole.Hotline.Background;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reports;
using NorthPole.Hotline.Scenarios;
using NorthPole.Hotline.Testing.Unit.MsTest.TestData;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Reports;

[TestClass]
public class ReportDispatcherTests
{
    [TestMethod]
    public async Task DispatchBackgroundReports_WhenPoolIsLoaded_PublishesThatManyReports()
    {
        // Arrange
        var publisher = new Mock<IReportPublisher>();
        var subject = CreateSubject(publisher.Object, LoadedPool());

        // Act
        var count = await subject.DispatchBackgroundReports(15, CancellationToken.None);

        // Assert
        count.ShouldBe(15);
        publisher.Verify(
            p => p.Publish(It.Is<IReadOnlyCollection<BehaviourReport>>(reports => reports.Count == 15), It.IsAny<CancellationToken>()),
            Times.Once
        );
    }

    [TestMethod]
    public async Task DispatchBackgroundReports_WhenPoolIsNotLoaded_PublishesNothing()
    {
        // Arrange
        var publisher = new Mock<IReportPublisher>();
        var subject = CreateSubject(publisher.Object, new ChildPoolState());

        // Act
        var count = await subject.DispatchBackgroundReports(15, CancellationToken.None);

        // Assert
        count.ShouldBe(0);
        publisher.Verify(
            p => p.Publish(It.IsAny<IReadOnlyCollection<BehaviourReport>>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [TestMethod]
    public async Task DispatchScenarioReports_WhenScenarioReportIsDue_PublishesIt()
    {
        // Arrange
        var publisher = new Mock<IReportPublisher>();
        var subject = CreateSubject(publisher.Object, LoadedPool(), out var runner);
        runner.Start(DemoScenario.BubbleFlip, BubbleFlipPlan.Create(Guid.NewGuid(), TimeSpan.FromMinutes(2)));

        // Act
        var count = await subject.DispatchScenarioReports(CancellationToken.None);

        // Assert
        count.ShouldBe(1);
        publisher.Verify(
            p => p.Publish(
                It.Is<IReadOnlyCollection<BehaviourReport>>(reports => reports.Single().Source.Scenario == DemoScenario.BubbleFlip),
                It.IsAny<CancellationToken>()
            ),
            Times.Once
        );
    }

    [TestMethod]
    public async Task DispatchScenarioReports_WhenNoScenarioRuns_PublishesNothing()
    {
        // Arrange
        var publisher = new Mock<IReportPublisher>();
        var subject = CreateSubject(publisher.Object, LoadedPool());

        // Act
        var count = await subject.DispatchScenarioReports(CancellationToken.None);

        // Assert
        count.ShouldBe(0);
        publisher.Verify(
            p => p.Publish(It.IsAny<IReadOnlyCollection<BehaviourReport>>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    private static ChildPoolState LoadedPool()
    {
        var state = new ChildPoolState();
        state.Replace(
            new ChildPool(ChildPools.CreateChildren(householdCount: 50, childrenPerHousehold: 2)),
            DateTimeOffset.UnixEpoch
        );
        return state;
    }

    private static ReportDispatcher CreateSubject(IReportPublisher publisher, ChildPoolState poolState) =>
        CreateSubject(publisher, poolState, out _);

    private static ReportDispatcher CreateSubject(
        IReportPublisher publisher,
        ChildPoolState poolState,
        out ScenarioRunner runner
    )
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 4, 0, 0, TimeSpan.Zero));
        var factory = new BehaviourReportFactory(time, "AU");
        runner = new ScenarioRunner(factory, time);

        return new ReportDispatcher(
            new BackgroundReportGenerator(factory, new Random(1)),
            poolState,
            runner,
            publisher,
            Options.Create(new HotlineOptions { CountryCode = "AU" }),
            NullLogger<ReportDispatcher>.Instance
        );
    }
}
