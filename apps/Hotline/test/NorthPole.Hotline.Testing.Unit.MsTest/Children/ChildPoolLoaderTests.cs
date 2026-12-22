using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Testing.Unit.MsTest.TestData;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Children;

[TestClass]
public class ChildPoolLoaderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 4, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public async Task Load_WhenRegistryReturnsChildren_ReplacesPoolAndStampsLoadTime()
    {
        // Arrange
        var registry = new Mock<IChildRegistry>();
        registry
            .Setup(r => r.SampleHouseholds("AU", 25_000, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ChildPools.CreateChildren(householdCount: 4, childrenPerHousehold: 2));
        var state = new ChildPoolState();
        var subject = CreateSubject(registry.Object, state, new FakeTimeProvider(Now));

        // Act
        var loaded = await subject.Load(CancellationToken.None);

        // Assert
        loaded.ShouldBeTrue();
        state.Pool.Count.ShouldBe(8);
        state.Loaded.ShouldBe(Now);
    }

    [TestMethod]
    public async Task Load_WhenRegistryFails_KeepsCurrentPool()
    {
        // Arrange
        var registry = new Mock<IChildRegistry>();
        registry
            .Setup(r => r.SampleHouseholds(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The database is unavailable."));
        var state = new ChildPoolState();
        var currentPool = new ChildPool(ChildPools.CreateChildren(householdCount: 3, childrenPerHousehold: 1));
        state.Replace(currentPool, Now);
        var subject = CreateSubject(registry.Object, state, new FakeTimeProvider(Now));

        // Act
        var loaded = await subject.Load(CancellationToken.None);

        // Assert
        loaded.ShouldBeFalse();
        state.Pool.ShouldBeSameAs(currentPool);
    }

    [TestMethod]
    public void IsRefreshDue_BeforeFirstLoad_ReturnsTrue()
    {
        // Arrange
        var subject = CreateSubject(Mock.Of<IChildRegistry>(), new ChildPoolState(), new FakeTimeProvider(Now));

        // Act
        var isDue = subject.IsRefreshDue();

        // Assert
        isDue.ShouldBeTrue();
    }

    [TestMethod]
    public void IsRefreshDue_WhenRefreshIsOffAndPoolIsLoaded_ReturnsFalse()
    {
        // Arrange
        var time = new FakeTimeProvider(Now);
        var state = new ChildPoolState();
        state.Replace(ChildPool.Empty, Now);
        var subject = CreateSubject(Mock.Of<IChildRegistry>(), state, time, poolRefreshMinutes: 0);
        time.Advance(TimeSpan.FromDays(1));

        // Act
        var isDue = subject.IsRefreshDue();

        // Assert
        isDue.ShouldBeFalse();
    }

    [TestMethod]
    [DataRow(59, false)]
    [DataRow(60, true)]
    public void IsRefreshDue_WhenRefreshIsHourly_ReturnsTrueOnlyAfterAnHour(int minutesSinceLoad, bool expected)
    {
        // Arrange
        var time = new FakeTimeProvider(Now);
        var state = new ChildPoolState();
        state.Replace(ChildPool.Empty, Now);
        var subject = CreateSubject(Mock.Of<IChildRegistry>(), state, time, poolRefreshMinutes: 60);
        time.Advance(TimeSpan.FromMinutes(minutesSinceLoad));

        // Act
        var isDue = subject.IsRefreshDue();

        // Assert
        isDue.ShouldBe(expected);
    }

    private static ChildPoolLoader CreateSubject(
        IChildRegistry registry,
        ChildPoolState state,
        TimeProvider timeProvider,
        int poolRefreshMinutes = 0
    ) =>
        new(
            registry,
            state,
            Options.Create(new HotlineOptions { CountryCode = "AU", PoolRefreshMinutes = poolRefreshMinutes }),
            timeProvider,
            NullLogger<ChildPoolLoader>.Instance
        );
}
