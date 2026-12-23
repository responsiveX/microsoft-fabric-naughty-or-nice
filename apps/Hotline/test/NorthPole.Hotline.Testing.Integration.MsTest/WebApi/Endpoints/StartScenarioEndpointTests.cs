using System.Net;
using Moq;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Data.Abstractions;
using Shouldly;

namespace NorthPole.Hotline.Testing.Integration.MsTest.WebApi.Endpoints;

[TestClass]
public class StartScenarioEndpointTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Handle_WhenScenarioIsIdle_Returns202Accepted()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PostAsync(new Uri("/api/scenarios/siblingSpree", UriKind.Relative), null, TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [TestMethod]
    public async Task Handle_WhenScenarioIsUnknown_Returns404NotFound()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PostAsync(new Uri("/api/scenarios/snowballFight", UriKind.Relative), null, TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [TestMethod]
    public async Task Handle_WhenScenarioIsInProgress_Returns409Conflict()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();
        using var first = await client.PostAsync(new Uri("/api/scenarios/siblingSpree", UriKind.Relative), null, TestContext.CancellationToken);

        // Act
        using var response = await client.PostAsync(new Uri("/api/scenarios/siblingSpree", UriKind.Relative), null, TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [TestMethod]
    public async Task Handle_WhenFeaturedChildIsNotInRegistry_Returns422UnprocessableEntity()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        factory.Registry
            .Setup(r => r.GetChild(FeaturedChildren.LittleTimmyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((RegistryChild?)null);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PostAsync(new Uri("/api/scenarios/bubbleFlip", UriKind.Relative), null, TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [TestMethod]
    public async Task Handle_WhenRegistryFails_Returns503ServiceUnavailable()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        factory.Registry
            .Setup(r => r.GetChild(FeaturedChildren.LittleTimmyId, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The database is resuming."));
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PostAsync(new Uri("/api/scenarios/bubbleFlip", UriKind.Relative), null, TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }
}
