using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NorthPole.Hotline.Background;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reports;
using NorthPole.Hotline.Scenarios;
using NorthPole.Hotline.Web.Api.Reports;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.WebApi.Reports;

[TestClass]
public class ScenarioReportServiceTests
{
    public TestContext TestContext { get; set; } = null!;

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task ExecuteAsync_WhenIntervalPasses_PublishesDueScenarioReports()
    {
        // Arrange
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 4, 0, 0, TimeSpan.Zero));
        using var published = new SemaphoreSlim(0);
        var publisher = new Mock<IReportPublisher>();
        publisher
            .Setup(p => p.Publish(It.IsAny<IReadOnlyCollection<BehaviourReport>>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                published.Release();
                return Task.CompletedTask;
            });
        using var subject = CreateSubject(publisher.Object, time);
        await subject.StartAsync(TestContext.CancellationToken);

        // Act
        var wasPublished = await AdvanceUntilPublished(time, published, TestContext.CancellationToken);
        await subject.StopAsync(TestContext.CancellationToken);

        // Assert
        wasPublished.ShouldBeTrue();
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenPublishFails_PublishesAgainNextInterval()
    {
        // Arrange
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 4, 0, 0, TimeSpan.Zero));
        using var published = new SemaphoreSlim(0);
        var callCount = 0;
        var publisher = new Mock<IReportPublisher>();
        publisher
            .Setup(p => p.Publish(It.IsAny<IReadOnlyCollection<BehaviourReport>>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                var isFirstCall = Interlocked.Increment(ref callCount) == 1;
                published.Release();
                return isFirstCall
                    ? Task.FromException(new InvalidOperationException("Event Hubs is unavailable."))
                    : Task.CompletedTask;
            });
        using var subject = CreateSubject(publisher.Object, time);
        await subject.StartAsync(TestContext.CancellationToken);

        // Act
        var firstPublished = await AdvanceUntilPublished(time, published, TestContext.CancellationToken);
        var secondPublished = await AdvanceUntilPublished(time, published, TestContext.CancellationToken);
        await subject.StopAsync(TestContext.CancellationToken);

        // Assert
        (firstPublished && secondPublished).ShouldBeTrue();
    }

    /// <summary>
    /// The service creates its timer on a background thread after StartAsync returns, so a single
    /// Advance can land before the timer exists. Advance one interval at a time until a publish happens.
    /// </summary>
    private static async Task<bool> AdvanceUntilPublished(
        FakeTimeProvider time,
        SemaphoreSlim published,
        CancellationToken cancellationToken
    )
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed < WaitLimit)
        {
            time.Advance(ScenarioReportService.SendInterval);
            if (await published.WaitAsync(TimeSpan.FromMilliseconds(50), cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Creates the service with a sibling spree running, so every interval has scenario reports due.</summary>
    private static ScenarioReportService CreateSubject(IReportPublisher publisher, FakeTimeProvider time)
    {
        var factory = new BehaviourReportFactory(time, "AU");
        var runner = new ScenarioRunner(factory, time);
        runner.Start(DemoScenario.SiblingSpree, SiblingSpreePlan.Create(reportCount: 214, TimeSpan.FromMinutes(20)));

        var dispatcher = new ReportDispatcher(
            new BackgroundReportGenerator(factory, new Random(1)),
            new ChildPoolState(),
            runner,
            publisher,
            Options.Create(new HotlineOptions { CountryCode = "AU" }),
            NullLogger<ReportDispatcher>.Instance
        );

        return new ScenarioReportService(dispatcher, time, NullLogger<ScenarioReportService>.Instance);
    }
}
