using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Testing.Unit.MsTest.TestData;
using NorthPole.Hotline.Web.Api.Children;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.WebApi.Children;

[TestClass]
public class ChildPoolServiceTests
{
    public TestContext TestContext { get; set; } = null!;

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    [TestMethod]
    public async Task ExecuteAsync_AtStartup_LoadsPool()
    {
        // Arrange
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 4, 0, 0, TimeSpan.Zero));
        var registry = new Mock<IChildRegistry>();
        registry
            .Setup(r => r.SampleHouseholds("AU", It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ChildPools.CreateChildren(householdCount: 10, childrenPerHousehold: 2));
        var state = new ChildPoolState();
        using var subject = CreateSubject(registry.Object, state, time);

        // Act
        await subject.StartAsync(TestContext.CancellationToken);
        var isLoaded = await WaitUntil(() => state.Loaded is not null, TestContext.CancellationToken);
        await subject.StopAsync(TestContext.CancellationToken);

        // Assert
        isLoaded.ShouldBeTrue();
    }

    [TestMethod]
    public async Task ExecuteAsync_WhenFirstLoadFails_LoadsPoolAfterOneMinute()
    {
        // Arrange
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 4, 0, 0, TimeSpan.Zero));
        using var attempted = new SemaphoreSlim(0);
        var callCount = 0;
        var registry = new Mock<IChildRegistry>();
        registry
            .Setup(r => r.SampleHouseholds("AU", It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                var isFirstCall = Interlocked.Increment(ref callCount) == 1;
                attempted.Release();
                return isFirstCall
                    ? Task.FromException<IReadOnlyList<RegistryChild>>(new InvalidOperationException("The database is resuming."))
                    : Task.FromResult(ChildPools.CreateChildren(householdCount: 10, childrenPerHousehold: 2));
            });
        var state = new ChildPoolState();
        using var subject = CreateSubject(registry.Object, state, time);
        await subject.StartAsync(TestContext.CancellationToken);
        (await attempted.WaitAsync(WaitLimit, TestContext.CancellationToken)).ShouldBeTrue();

        // Act
        time.Advance(ChildPoolService.CheckInterval);
        var isLoaded = await WaitUntil(() => state.Loaded is not null, TestContext.CancellationToken);
        await subject.StopAsync(TestContext.CancellationToken);

        // Assert
        isLoaded.ShouldBeTrue();
    }

    private static ChildPoolService CreateSubject(IChildRegistry registry, ChildPoolState state, TimeProvider time)
    {
        var loader = new ChildPoolLoader(
            registry,
            state,
            Options.Create(new HotlineOptions { CountryCode = "AU" }),
            time,
            NullLogger<ChildPoolLoader>.Instance
        );

        return new ChildPoolService(loader, time);
    }

    /// <summary>The load finishes on another thread after the registry returns, so poll for its result.</summary>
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
