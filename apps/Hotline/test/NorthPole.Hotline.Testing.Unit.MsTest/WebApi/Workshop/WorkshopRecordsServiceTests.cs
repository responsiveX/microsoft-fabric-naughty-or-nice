using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Testing.Unit.MsTest.TestData;
using NorthPole.Hotline.Web.Api.Workshop;
using NorthPole.Hotline.Workshop;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.WebApi.Workshop;

[TestClass]
public class WorkshopRecordsServiceTests
{
    public TestContext TestContext { get; set; } = null!;

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task ExecuteAsync_AtStartup_LoadsRecords()
    {
        // Arrange
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 4, 0, 0, TimeSpan.Zero));
        var reader = new Mock<IWorkshopRecordReader>();
        reader.Setup(r => r.ReadAll(It.IsAny<CancellationToken>())).ReturnsAsync(WorkshopRecords.CreateCountry("AU", 3));
        var state = new WorkshopRecordsState();
        using var subject = CreateSubject(reader.Object, state, time);

        // Act
        await subject.StartAsync(TestContext.CancellationToken);
        var isLoaded = await WaitUntil(() => state.Records is not null, TestContext.CancellationToken);
        await subject.StopAsync(TestContext.CancellationToken);

        // Assert
        isLoaded.ShouldBeTrue();
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenFirstLoadFails_LoadsRecordsAfterOneMinute()
    {
        // Arrange
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 4, 0, 0, TimeSpan.Zero));
        using var attempted = new SemaphoreSlim(0);
        var callCount = 0;
        var reader = new Mock<IWorkshopRecordReader>();
        reader
            .Setup(r => r.ReadAll(It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                var isFirstCall = Interlocked.Increment(ref callCount) == 1;
                attempted.Release();
                return isFirstCall
                    ? Task.FromException<IReadOnlyList<WorkshopApiRecord>>(new InvalidOperationException("The blob was not found."))
                    : Task.FromResult(WorkshopRecords.CreateCountry("AU", 3));
            });
        var state = new WorkshopRecordsState();
        using var subject = CreateSubject(reader.Object, state, time);
        await subject.StartAsync(TestContext.CancellationToken);
        (await attempted.WaitAsync(WaitLimit, TestContext.CancellationToken)).ShouldBeTrue();

        // Act
        time.Advance(WorkshopRecordsService.RetryInterval);
        var isLoaded = await WaitUntil(() => state.Records is not null, TestContext.CancellationToken);
        await subject.StopAsync(TestContext.CancellationToken);

        // Assert
        isLoaded.ShouldBeTrue();
    }

    [TestMethod]
    public async Task ExecuteAsync_AfterSuccessfulLoad_DoesNotLoadAgain()
    {
        // Arrange
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 4, 0, 0, TimeSpan.Zero));
        var reader = new Mock<IWorkshopRecordReader>();
        reader.Setup(r => r.ReadAll(It.IsAny<CancellationToken>())).ReturnsAsync(WorkshopRecords.CreateCountry("AU", 3));
        var state = new WorkshopRecordsState();
        using var subject = CreateSubject(reader.Object, state, time);
        await subject.StartAsync(TestContext.CancellationToken);
        (await WaitUntil(() => state.Records is not null, TestContext.CancellationToken)).ShouldBeTrue();

        // Act
        time.Advance(TimeSpan.FromMinutes(10));
        await subject.ExecuteTask!.WaitAsync(WaitLimit, TestContext.CancellationToken);

        // Assert
        reader.Verify(r => r.ReadAll(It.IsAny<CancellationToken>()), Times.Once);
    }

    private static WorkshopRecordsService CreateSubject(IWorkshopRecordReader reader, WorkshopRecordsState state, TimeProvider time) =>
        new(new WorkshopRecordsLoader(reader, state, time, NullLogger<WorkshopRecordsLoader>.Instance), time);

    /// <summary>The load finishes on another thread after the reader returns, so poll for its result.</summary>
    private static async Task<bool> WaitUntil(Func<bool> condition, CancellationToken cancellationToken)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (waited.Elapsed > WaitLimit)
            {
                return false;
            }

            await Task.Delay(10, cancellationToken);
        }

        return true;
    }
}
