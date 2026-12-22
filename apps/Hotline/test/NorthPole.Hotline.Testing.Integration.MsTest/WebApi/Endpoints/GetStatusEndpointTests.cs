using System.Net.Http.Json;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Web.Api.Endpoints;
using NorthPole.Hotline.Workshop;
using Shouldly;

namespace NorthPole.Hotline.Testing.Integration.MsTest.WebApi.Endpoints;

[TestClass]
public class GetStatusEndpointTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Handle_WhenScenarioIsRunning_ReportsItsProgress()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        factory.PublisherMetrics.SetupGet(m => m.SentEventCount).Returns(42);
        using var client = factory.CreateClient();
        using var started = await client.PostAsync(new Uri("/api/scenarios/siblingSpree", UriKind.Relative), null, TestContext.CancellationToken);

        // Act
        var status = await client.GetFromJsonAsync<StatusResponse>(new Uri("/api/status", UriKind.Relative), TestContext.CancellationToken);

        // Assert
        status.ShouldNotBeNull();
        status.ShouldSatisfyAllConditions(
            () => status.Background.ShouldBe(new BackgroundStatus(true, 150, 500, 3.077)),
            () => status.Pool.ShouldBe(new PoolStatus(0, null)),
            () => status.Publisher.SentEventCount.ShouldBe(42),
            () => status.Scenarios.ShouldHaveSingleItem().Scenario.ShouldBe("siblingSpree"),
            () => status.Workshop.ShouldBe(new WorkshopStatus(false, 0, null, null, false))
        );
    }

    [TestMethod]
    public async Task Handle_WhenWorkshopRecordsAreLoadedDuringOutage_ReportsBoth()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory(
            settings: new Dictionary<string, string?> { ["WorkshopApi:OutageMessage"] = "An elf tidied up the server room." }
        );
        var loaded = new DateTimeOffset(2026, 12, 1, 4, 0, 0, TimeSpan.Zero);
        factory.WorkshopState.Replace(new WorkshopRecordSet([CreateRecord(), CreateRecord() with { ReportId = "r-2" }]), loaded);
        using var client = factory.CreateClient();

        // Act
        var status = await client.GetFromJsonAsync<StatusResponse>(new Uri("/api/status", UriKind.Relative), TestContext.CancellationToken);

        // Assert
        status.ShouldNotBeNull().Workshop.ShouldBe(new WorkshopStatus(true, 2, loaded, null, true));
    }

    private static WorkshopApiRecord CreateRecord() =>
        new()
        {
            ApiPage = 1,
            ReportId = "r-1",
            CountryCode = "AU",
            WorkbenchName = "Bench 01 - Tinsel Row",
            GiftTier = "Sleigh-Grade",
            AgeRange = "6-8",
            GiftsOnHand = "1200",
            ProductionRatePerDay = "350",
            ElvesAssigned = "4",
            ReportedAt = "2026-11-28T14:03:07Z",
            ReportedBy = "Tinsel",
        };
}
