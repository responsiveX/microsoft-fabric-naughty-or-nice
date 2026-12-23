using System.Net;
using Shouldly;

namespace NorthPole.Hotline.Testing.Integration.MsTest.WebApi.Endpoints;

[TestClass]
public class StopScenarioEndpointTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Handle_WhenScenarioIsRunning_Returns204NoContent()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();
        using var started = await client.PostAsync(new Uri("/api/scenarios/siblingSpree", UriKind.Relative), null, TestContext.CancellationToken);

        // Act
        using var response = await client.DeleteAsync(new Uri("/api/scenarios/siblingSpree", UriKind.Relative), TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [TestMethod]
    [DataRow("siblingSpree", DisplayName = "Not running")]
    [DataRow("snowballFight", DisplayName = "Unknown")]
    public async Task Handle_WhenScenarioIsNotRunning_Returns404NotFound(string scenarioName)
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        using var response = await client.DeleteAsync(new Uri($"/api/scenarios/{scenarioName}", UriKind.Relative), TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
