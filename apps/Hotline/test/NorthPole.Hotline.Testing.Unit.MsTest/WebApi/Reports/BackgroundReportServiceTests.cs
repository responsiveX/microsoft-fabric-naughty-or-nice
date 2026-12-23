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
using NorthPole.Hotline.Web.Api.Reports;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.WebApi.Reports;

[TestClass]
public class BackgroundReportServiceTests
{
    public TestContext TestContext { get; set; } = null!;

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);
    private static readonly ReportDelayRange FixedRange = ReportDelayRange.FromMilliseconds(200, 200);

    [TestMethod]
    public async Task ExecuteAsync_WhenEnabled_PublishesReports()
    {
        // Arrange
        var time = CreateTime();
        using var publisher = new RecordingPublisher();
        var settings = new BackgroundSettings(true, FixedRange);
        using var subject = CreateSubject(publisher.Mock.Object, settings, time);
        await subject.StartAsync(TestContext.CancellationToken);

        // Act
        var wasPublished = await AdvanceUntilPublished(time, publisher, FixedRange.MaxDelay, TestContext.CancellationToken);
        await subject.StopAsync(TestContext.CancellationToken);

        // Assert
        wasPublished.ShouldBeTrue();
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenDisabled_PublishesNothing()
    {
        // Arrange
        var time = CreateTime();
        using var publisher = new RecordingPublisher();
        var settings = new BackgroundSettings(false, FixedRange);
        using var subject = CreateSubject(publisher.Mock.Object, settings, time);
        await subject.StartAsync(TestContext.CancellationToken);

        // Act
        for (var step = 0; step < 20; step++)
        {
            time.Advance(FixedRange.MaxDelay);
            await Task.Delay(TimeSpan.FromMilliseconds(5), TestContext.CancellationToken);
        }

        await subject.StopAsync(TestContext.CancellationToken);

        // Assert
        publisher.ReportCounts.ShouldBeEmpty();
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenStartedDuringStop_PublishesReports()
    {
        // Arrange
        var time = CreateTime();
        using var publisher = new RecordingPublisher();
        var settings = new BackgroundSettings(false, FixedRange);
        using var subject = CreateSubject(publisher.Mock.Object, settings, time);
        await subject.StartAsync(TestContext.CancellationToken);

        // Act
        settings.Start();
        var wasPublished = await AdvanceUntilPublished(time, publisher, FixedRange.MaxDelay, TestContext.CancellationToken);
        await subject.StopAsync(TestContext.CancellationToken);

        // Assert
        wasPublished.ShouldBeTrue();
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenRateChangesDuringLongDelay_UsesNewRateAtOnce()
    {
        // Arrange
        var time = CreateTime();
        using var publisher = new RecordingPublisher();
        var settings = new BackgroundSettings(true, ReportDelayRange.FromMilliseconds(3_600_000, 3_600_000));
        using var subject = CreateSubject(publisher.Mock.Object, settings, time);
        await subject.StartAsync(TestContext.CancellationToken);

        // Act
        settings.SetDelayRange(FixedRange);
        var wasPublished = await AdvanceUntilPublished(time, publisher, FixedRange.MaxDelay, TestContext.CancellationToken);
        await subject.StopAsync(TestContext.CancellationToken);

        // Assert
        wasPublished.ShouldBeTrue();
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenPublishFails_PublishesAgainAfterNextDelay()
    {
        // Arrange
        var time = CreateTime();
        using var publisher = new RecordingPublisher(failFirstCall: true);
        var settings = new BackgroundSettings(true, FixedRange);
        using var subject = CreateSubject(publisher.Mock.Object, settings, time);
        await subject.StartAsync(TestContext.CancellationToken);

        // Act
        var firstPublished = await AdvanceUntilPublished(time, publisher, FixedRange.MaxDelay, TestContext.CancellationToken);
        var secondPublished = await AdvanceUntilPublished(time, publisher, FixedRange.MaxDelay, TestContext.CancellationToken);
        await subject.StopAsync(TestContext.CancellationToken);

        // Assert
        (firstPublished && secondPublished).ShouldBeTrue();
    }

    private static FakeTimeProvider CreateTime() => new(new DateTimeOffset(2026, 12, 1, 4, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The service waits on a background thread after StartAsync returns, so a single Advance can
    /// land before the wait starts. Advance one step at a time until a publish happens.
    /// </summary>
    private static async Task<bool> AdvanceUntilPublished(
        FakeTimeProvider time,
        RecordingPublisher publisher,
        TimeSpan step,
        CancellationToken cancellationToken
    )
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.Elapsed < WaitLimit)
        {
            time.Advance(step);
            if (await publisher.Published.WaitAsync(PollInterval, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    private static BackgroundReportService CreateSubject(
        IReportPublisher publisher,
        BackgroundSettings settings,
        FakeTimeProvider time
    )
    {
        var factory = new BehaviourReportFactory(time, "AU");
        var poolState = new ChildPoolState();
        poolState.Replace(
            new ChildPool(ChildPools.CreateChildren(householdCount: 50, childrenPerHousehold: 2)),
            time.GetUtcNow()
        );

        var dispatcher = new ReportDispatcher(
            new BackgroundReportGenerator(factory, new Random(1)),
            poolState,
            new ScenarioRunner(factory, time),
            publisher,
            Options.Create(new HotlineOptions { CountryCode = "AU" }),
            NullLogger<ReportDispatcher>.Instance
        );

        return new BackgroundReportService(
            dispatcher,
            settings,
            new BackgroundReportSchedule(new Random(1)),
            time,
            NullLogger<BackgroundReportService>.Instance
        );
    }

    private sealed class RecordingPublisher : IDisposable
    {
        private readonly List<int> _reportCounts = [];
        private readonly Lock _lock = new();
        private int _callCount;

        public RecordingPublisher(bool failFirstCall = false)
        {
            Mock
                .Setup(p => p.Publish(It.IsAny<IReadOnlyCollection<BehaviourReport>>(), It.IsAny<CancellationToken>()))
                .Returns((IReadOnlyCollection<BehaviourReport> reports, CancellationToken _) =>
                {
                    var isFirstCall = Interlocked.Increment(ref _callCount) == 1;
                    lock (_lock)
                    {
                        _reportCounts.Add(reports.Count);
                    }

                    Published.Release();
                    return failFirstCall && isFirstCall
                        ? Task.FromException(new InvalidOperationException("Event Hubs is unavailable."))
                        : Task.CompletedTask;
                });
        }

        public Mock<IReportPublisher> Mock { get; } = new();

        public SemaphoreSlim Published { get; } = new(0);

        public IReadOnlyList<int> ReportCounts
        {
            get
            {
                lock (_lock)
                {
                    return [.. _reportCounts];
                }
            }
        }

        public void Dispose() => Published.Dispose();
    }
}
