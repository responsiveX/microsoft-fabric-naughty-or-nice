using System.Net;
using System.Net.Http.Json;
using System.Text;
using NorthPole.Hotline.Web.Api.Endpoints;
using Shouldly;

namespace NorthPole.Hotline.Testing.Integration.MsTest.WebApi.Endpoints;

[TestClass]
public class BackgroundEndpointsTests
{
    private static readonly Uri BackgroundUri = new("/api/background", UriKind.Relative);
    private static readonly Uri StartUri = new("/api/background/start", UriKind.Relative);
    private static readonly Uri StopUri = new("/api/background/stop", UriKind.Relative);
    private static readonly Uri RateUri = new("/api/background/rate", UriKind.Relative);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task GetBackground_WhenNothingChanged_ReturnsConfiguredSettings()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        var status = await client.GetFromJsonAsync<BackgroundStatus>(BackgroundUri, TestContext.CancellationToken);

        // Assert
        status.ShouldBe(new BackgroundStatus(true, 150, 500, 3.077));
    }

    [TestMethod]
    public async Task StopBackground_WhenRunning_ReturnsDisabledSettings()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PostAsync(StopUri, null, TestContext.CancellationToken);
        var status = await response.Content.ReadFromJsonAsync<BackgroundStatus>(TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        status.ShouldNotBeNull().Enabled.ShouldBeFalse();
    }

    [TestMethod]
    public async Task StartBackground_AfterStop_ReturnsEnabledSettings()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();
        using var stopped = await client.PostAsync(StopUri, null, TestContext.CancellationToken);

        // Act
        using var response = await client.PostAsync(StartUri, null, TestContext.CancellationToken);
        var status = await response.Content.ReadFromJsonAsync<BackgroundStatus>(TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        status.ShouldNotBeNull().Enabled.ShouldBeTrue();
    }

    [TestMethod]
    public async Task SetBackgroundRate_WhenBodyIsValid_ReturnsUpdatedSettings()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PutAsJsonAsync(
            RateUri,
            new { minDelayMilliseconds = 100, maxDelayMilliseconds = 400 },
            TestContext.CancellationToken
        );
        var status = await response.Content.ReadFromJsonAsync<BackgroundStatus>(TestContext.CancellationToken);

        // Assert
        status.ShouldBe(new BackgroundStatus(true, 100, 400, 4));
    }

    [TestMethod]
    public async Task SetBackgroundRate_WhenFieldIsMissing_KeepsItsValue()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        using var response = await client.PutAsJsonAsync(
            RateUri,
            new { maxDelayMilliseconds = 1000 },
            TestContext.CancellationToken
        );
        var status = await response.Content.ReadFromJsonAsync<BackgroundStatus>(TestContext.CancellationToken);

        // Assert
        status.ShouldNotBeNull();
        status.MinDelayMilliseconds.ShouldBe(150);
        status.MaxDelayMilliseconds.ShouldBe(1000);
    }

    [TestMethod]
    [DataRow("{ not json", DisplayName = "Malformed JSON")]
    [DataRow("null", DisplayName = "JSON null")]
    [DataRow("{ \"minDelayMilliseconds\": 0 }", DisplayName = "Zero minimum")]
    [DataRow("{ \"maxDelayMilliseconds\": 3600001 }", DisplayName = "Maximum above one hour")]
    [DataRow("{ \"minDelayMilliseconds\": 600 }", DisplayName = "Minimum above current maximum")]
    [DataRow("{ \"minDelayMilliseconds\": 1.5 }", DisplayName = "Fractional delay")]
    public async Task SetBackgroundRate_WhenBodyIsInvalid_Returns400BadRequest(string body)
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        // Act
        using var response = await client.PutAsync(RateUri, content, TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [TestMethod]
    public async Task SetBackgroundRate_WhenBodyIsNotJson_Returns415UnsupportedMediaType()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();
        using var content = new StringContent("minDelayMilliseconds=100", Encoding.UTF8, "text/plain");

        // Act
        using var response = await client.PutAsync(RateUri, content, TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
    }
}
