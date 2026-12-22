using System.Net;
using System.Text.Json.Nodes;
using Shouldly;

namespace NorthPole.Hotline.Testing.Integration.MsTest.WebApi.OpenApi;

[TestClass]
public class SwaggerPageTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task SwaggerPage_WhenRequested_ReturnsThePage()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(new Uri("/swagger/index.html", UriKind.Relative), TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.CancellationToken)).ShouldContain("Ho Ho Hotline and WRAP");
    }

    [TestMethod]
    [DataRow("/api/status", "get", "Ho Ho Hotline")]
    [DataRow("/api/scenarios/{scenarioName}", "post", "Ho Ho Hotline")]
    [DataRow("/api/production", "get", "WRAP")]
    public async Task OpenApiDocument_ForOperation_HasItsApiTag(string path, string method, string expectedTag)
    {
        // Arrange
        var document = await GetDocument();

        // Act
        var tags = document["paths"]![path]![method]!["tags"]!.AsArray().Select(tag => tag!.GetValue<string>());

        // Assert
        tags.ShouldBe([expectedTag]);
    }

    private async Task<JsonNode> GetDocument()
    {
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();
        var json = await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.CancellationToken);
        return JsonNode.Parse(json).ShouldNotBeNull();
    }
}
