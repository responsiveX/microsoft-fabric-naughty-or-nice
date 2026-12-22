using System.Net;
using System.Net.Http.Json;
using Moq;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Web.Api.Endpoints;
using Shouldly;

namespace NorthPole.Hotline.Testing.Integration.MsTest.WebApi.Endpoints;

[TestClass]
public class RefreshChildPoolEndpointTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Handle_WhenRegistryReturnsChildren_ReturnsNewPool()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        var householdId = Guid.NewGuid();
        var cityId = Guid.NewGuid();
        factory.Registry
            .Setup(r => r.SampleHouseholds("AU", It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new RegistryChild(Guid.NewGuid(), householdId, cityId),
                new RegistryChild(Guid.NewGuid(), householdId, cityId),
            ]);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PostAsync(new Uri("/api/pool/refresh", UriKind.Relative), null, TestContext.CancellationToken);
        var pool = await response.Content.ReadFromJsonAsync<PoolStatus>(TestContext.CancellationToken);

        // Assert
        pool.ShouldNotBeNull().ChildCount.ShouldBe(2);
    }

    [TestMethod]
    public async Task Handle_WhenRegistryFails_Returns503ServiceUnavailable()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        factory.Registry
            .Setup(r => r.SampleHouseholds("AU", It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The database is resuming."));
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PostAsync(new Uri("/api/pool/refresh", UriKind.Relative), null, TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }
}
