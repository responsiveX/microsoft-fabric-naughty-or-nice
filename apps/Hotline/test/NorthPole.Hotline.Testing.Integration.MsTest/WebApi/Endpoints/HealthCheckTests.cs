using System.Net;
using Shouldly;

namespace NorthPole.Hotline.Testing.Integration.MsTest.WebApi.Endpoints;

[TestClass]
public class HealthCheckTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task HealthCheck_WhenAppIsRunning_ReturnsOk()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(new Uri("/healthz", UriKind.Relative), TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
