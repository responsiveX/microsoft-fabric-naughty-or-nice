using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Data.Azure.Blobs;
using NorthPole.Hotline.Workshop;
using Shouldly;

namespace NorthPole.Hotline.Testing.Integration.MsTest.WebApi.Workshop;

[TestClass]
public class GetProductionEndpointTests
{
    private const string OutageMessage = "An elf tidied up the server room.";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Handle_ForFirstPage_ReturnsEnvelopeWithNextLink()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        factory.WorkshopState.Replace(CreateRecords(3, 3, 2), DateTimeOffset.UnixEpoch);
        using var client = factory.CreateClient();

        // Act
        using var body = await GetJson(client, "/api/production?countryCode=AU");

        // Assert
        var root = body.RootElement;
        root.GetProperty("countryCode").GetString().ShouldBe("AU");
        root.GetProperty("page").GetInt32().ShouldBe(1);
        root.GetProperty("pageSize").GetInt32().ShouldBe(3);
        root.GetProperty("totalPages").GetInt32().ShouldBe(3);
        root.GetProperty("totalRecords").GetInt32().ShouldBe(8);
        root.GetProperty("nextLink").GetString().ShouldBe("http://localhost/api/production?countryCode=AU&page=2");
        root.GetProperty("records").EnumerateArray().Select(r => r.GetProperty("reportId").GetString())
            .ShouldBe(["AU-1-1", "AU-1-2", "AU-1-3"]);
    }

    [TestMethod]
    public async Task Handle_ForRecord_WritesCamelCaseKeysWithWorkbenchNameAndNoWorkbenchId()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        factory.WorkshopState.Replace(CreateRecords(1), DateTimeOffset.UnixEpoch);
        using var client = factory.CreateClient();

        // Act
        using var body = await GetJson(client, "/api/production?countryCode=AU");

        // Assert
        var record = body.RootElement.GetProperty("records")[0];
        record.EnumerateObject().Select(property => property.Name).ShouldBe([
            "reportId", "countryCode", "workbenchName", "giftTier", "ageRange", "giftsOnHand",
            "productionRatePerDay", "elvesAssigned", "reportedAt", "reportedBy",
        ]);
        record.GetProperty("workbenchName").GetString().ShouldBe("Bench 01 - Tinsel Row");
        record.GetProperty("ageRange").GetString().ShouldBe("six-ish to eight");
    }

    [TestMethod]
    public async Task Handle_ForQuantities_WritesNumbersStringsAndNulls()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        var record = CreateRecord("AU", 1, 1) with { GiftsOnHand = "-40", ProductionRatePerDay = "heaps", ElvesAssigned = "" };
        var other = CreateRecord("AU", 1, 2) with { GiftsOnHand = "1200 gifts", ProductionRatePerDay = "350", ElvesAssigned = "1 elf" };
        factory.WorkshopState.Replace(new WorkshopRecordSet([record, other]), DateTimeOffset.UnixEpoch);
        using var client = factory.CreateClient();

        // Act
        using var body = await GetJson(client, "/api/production?countryCode=AU");

        // Assert
        var records = body.RootElement.GetProperty("records");
        records[0].GetProperty("giftsOnHand").GetInt64().ShouldBe(-40);
        records[0].GetProperty("productionRatePerDay").GetString().ShouldBe("heaps");
        records[0].GetProperty("elvesAssigned").ValueKind.ShouldBe(JsonValueKind.Null);
        records[1].GetProperty("giftsOnHand").GetString().ShouldBe("1200 gifts");
        records[1].GetProperty("productionRatePerDay").GetInt64().ShouldBe(350);
        records[1].GetProperty("elvesAssigned").GetString().ShouldBe("1 elf");
    }

    [TestMethod]
    public async Task Handle_ForLastPage_LeavesOutNextLink()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        factory.WorkshopState.Replace(CreateRecords(3, 2), DateTimeOffset.UnixEpoch);
        using var client = factory.CreateClient();

        // Act
        using var body = await GetJson(client, "/api/production?countryCode=AU&page=2");

        // Assert
        body.RootElement.TryGetProperty("nextLink", out _).ShouldBeFalse();
        body.RootElement.GetProperty("records").GetArrayLength().ShouldBe(2);
    }

    [TestMethod]
    [DataRow("countryCode=AU&page=9", "AU", 2, DisplayName = "Past the last page")]
    [DataRow("countryCode=NZ", "NZ", 0, DisplayName = "Country with no records")]
    public async Task Handle_WhenPageHasNoRecords_ReturnsEmptyRecordsWithoutNextLink(string query, string countryCode, int totalPages)
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        factory.WorkshopState.Replace(CreateRecords(3, 2), DateTimeOffset.UnixEpoch);
        using var client = factory.CreateClient();

        // Act
        using var body = await GetJson(client, $"/api/production?{query}");

        // Assert
        var root = body.RootElement;
        root.GetProperty("countryCode").GetString().ShouldBe(countryCode);
        root.GetProperty("totalPages").GetInt32().ShouldBe(totalPages);
        root.GetProperty("records").GetArrayLength().ShouldBe(0);
        root.TryGetProperty("nextLink", out _).ShouldBeFalse();
    }

    [TestMethod]
    [DataRow("", "countryCode", DisplayName = "No country")]
    [DataRow("countryCode=", "countryCode", DisplayName = "Empty country")]
    [DataRow("countryCode=AU&page=0", "page", DisplayName = "Page 0")]
    [DataRow("countryCode=AU&page=abc", "page", DisplayName = "Page that is not a number")]
    public async Task Handle_WhenQueryIsNotValid_ReturnsBadRequestNamingTheValue(string query, string invalidValue)
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        factory.WorkshopState.Replace(CreateRecords(3), DateTimeOffset.UnixEpoch);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(new Uri($"/api/production?{query}", UriKind.Relative), TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(TestContext.CancellationToken);
        problem.ShouldNotBeNull().Errors.Keys.ShouldContain(invalidValue);
    }

    [TestMethod]
    public async Task Handle_BeforeRecordsAreLoaded_ReturnsServiceUnavailable()
    {
        // Arrange
        await using var factory = new HotlineApplicationFactory();
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(new Uri("/api/production?countryCode=AU", UriKind.Relative), TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.CancellationToken);
        problem.ShouldNotBeNull().Title.ShouldBe("Workshop Records Not Loaded");
    }

    [TestMethod]
    public async Task Handle_WhenOutageMessageIsSet_ReturnsServiceUnavailableWithMessage()
    {
        // Arrange
        await using var factory = CreateOutageFactory();
        factory.WorkshopState.Replace(CreateRecords(3), DateTimeOffset.UnixEpoch);
        using var client = factory.CreateClient();

        // Act
        using var response = await client.GetAsync(new Uri("/api/production?countryCode=AU", UriKind.Relative), TestContext.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.CancellationToken);
        problem.ShouldNotBeNull().Detail.ShouldBe(OutageMessage);
    }

    [TestMethod]
    public async Task Handle_WhenOutageMessageIsSet_LeavesHealthCheckAndHotlineEndpointsWorking()
    {
        // Arrange
        await using var factory = CreateOutageFactory();
        using var client = factory.CreateClient();

        // Act
        using var health = await client.GetAsync(new Uri("/healthz", UriKind.Relative), TestContext.CancellationToken);
        using var status = await client.GetAsync(new Uri("/api/status", UriKind.Relative), TestContext.CancellationToken);

        // Assert
        health.StatusCode.ShouldBe(HttpStatusCode.OK);
        status.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [TestMethod]
    public async Task Handle_ForGeneratedRecordsFile_ServesEveryRowOnceInOrderByFollowingNextLink()
    {
        // Arrange
        var path = DevEnvironment.GetRequired("WorkshopRecordsCsvPath");
        IReadOnlyList<WorkshopApiRecord> rows;
        await using (var file = File.OpenRead(path))
        {
            rows = WorkshopRecordsCsvParser.Parse(file);
        }

        await using var factory = new HotlineApplicationFactory();
        factory.WorkshopState.Replace(new WorkshopRecordSet(rows), DateTimeOffset.UnixEpoch);
        using var client = factory.CreateClient();
        var served = new List<JsonElement>();
        var pageCount = 0;

        // Act
        for (Uri? next = new("/api/production?countryCode=AU", UriKind.Relative); next is not null; pageCount++)
        {
            using var body = await GetJson(client, next.ToString());
            served.AddRange(body.RootElement.GetProperty("records").EnumerateArray().Select(record => record.Clone()));
            next = body.RootElement.TryGetProperty("nextLink", out var nextLink) ? new Uri(nextLink.GetString()!) : null;
        }

        // Assert
        pageCount.ShouldBe(rows.Max(row => row.ApiPage));
        served.Count.ShouldBe(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var record = served[i];
            record.GetProperty("reportId").GetString().ShouldBe(row.ReportId);
            record.GetProperty("workbenchName").GetString().ShouldBe(row.WorkbenchName);
            record.GetProperty("ageRange").GetString().ShouldBe(row.AgeRange);
            ShouldMatchRawQuantity(record.GetProperty("giftsOnHand"), row.GiftsOnHand);
            ShouldMatchRawQuantity(record.GetProperty("productionRatePerDay"), row.ProductionRatePerDay);
            ShouldMatchRawQuantity(record.GetProperty("elvesAssigned"), row.ElvesAssigned);
        }
    }

    /// <summary>Checks the JSON type rule: a plain integer is a number, empty is null, anything else is the same string.</summary>
    private static void ShouldMatchRawQuantity(JsonElement value, string raw)
    {
        if (raw.Length == 0)
        {
            value.ValueKind.ShouldBe(JsonValueKind.Null);
        }
        else if (long.TryParse(raw, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var number))
        {
            value.GetInt64().ShouldBe(number);
        }
        else
        {
            value.GetString().ShouldBe(raw);
        }
    }

    private static HotlineApplicationFactory CreateOutageFactory() =>
        new(settings: new Dictionary<string, string?> { ["WorkshopApi:OutageMessage"] = OutageMessage });

    private async Task<JsonDocument> GetJson(HttpClient client, string path)
    {
        // A nextLink is absolute; the other paths are relative to the test server.
        using var response = await client.GetAsync(new Uri(path, UriKind.RelativeOrAbsolute), TestContext.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.CancellationToken));
    }

    /// <summary>Creates Australian records, with the given number of records on each page.</summary>
    private static WorkshopRecordSet CreateRecords(params int[] recordsPerPage) =>
        new(recordsPerPage.SelectMany((count, index) => Enumerable.Range(1, count).Select(position => CreateRecord("AU", index + 1, position))));

    private static WorkshopApiRecord CreateRecord(string countryCode, int apiPage, int position) =>
        new()
        {
            ApiPage = apiPage,
            ReportId = $"{countryCode}-{apiPage}-{position}",
            CountryCode = countryCode,
            WorkbenchName = $"Bench {position:00} - Tinsel Row",
            GiftTier = "Sleigh-Grade",
            AgeRange = "six-ish to eight",
            GiftsOnHand = "1200 gifts",
            ProductionRatePerDay = "350",
            ElvesAssigned = "heaps",
            ReportedAt = "2026-11-28T14:03:07Z",
            ReportedBy = "Tinsel",
        };
}
