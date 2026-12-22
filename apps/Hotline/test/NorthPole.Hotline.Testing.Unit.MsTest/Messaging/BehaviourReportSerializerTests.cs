using System.Text;
using System.Text.Json.Nodes;
using NorthPole.Hotline.Messaging.Abstractions;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Messaging;

[TestClass]
public class BehaviourReportSerializerTests
{
    // An example behaviour report event, in the format that the Hotline sends to Event Hubs.
    private const string SpecExampleJson = """
        {
          "schemaVersion": 1,
          "eventId": "6b1f3d2a-9c4e-4f7a-b8d2-1e5a7c9f0b34",
          "eventType": "naughtyDeedReported",
          "reported": "2026-12-01T04:12:09.512Z",
          "countryCode": "AU",
          "child": {
            "id": "00000000-0000-4000-8000-000000000002"
          },
          "reporter": {
            "type": "sibling",
            "id": "SIB-00000000-0000-4000-8000-000000000003",
            "childId": "00000000-0000-4000-8000-000000000003"
          },
          "behaviour": {
            "code": "touchedMyStuff",
            "description": "Touched my stuff",
            "severity": 2
          },
          "source": {
            "appVersion": "1.0.0",
            "scenario": "siblingSpree"
          }
        }
        """;

    [TestMethod]
    public void SerializeToUtf8Bytes_ForSpecExample_MatchesSchemaExample()
    {
        // Arrange
        var report = new BehaviourReport
        {
            EventId = Guid.Parse("6b1f3d2a-9c4e-4f7a-b8d2-1e5a7c9f0b34"),
            EventType = BehaviourEventType.NaughtyDeedReported,
            Reported = new DateTimeOffset(2026, 12, 1, 4, 12, 9, 512, TimeSpan.Zero),
            CountryCode = "AU",
            Child = new ReportedChild { Id = Guid.Parse("00000000-0000-4000-8000-000000000002") },
            Reporter = new Reporter
            {
                Type = ReporterType.Sibling,
                Id = "SIB-00000000-0000-4000-8000-000000000003",
                ChildId = Guid.Parse("00000000-0000-4000-8000-000000000003"),
            },
            Behaviour = new ReportedBehaviour
            {
                Code = BehaviourCode.TouchedMyStuff,
                Description = "Touched my stuff",
                Severity = 2,
            },
            Source = new ReportSource { AppVersion = "1.0.0", Scenario = DemoScenario.SiblingSpree },
        };

        // Act
        var json = Encoding.UTF8.GetString(BehaviourReportSerializer.SerializeToUtf8Bytes(report));

        // Assert
        JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(SpecExampleJson)).ShouldBeTrue(json);
    }

    [TestMethod]
    public void SerializeToUtf8Bytes_ForBackgroundParentReport_WritesNullReporterChildIdAndScenario()
    {
        // Arrange
        var report = CreateReport(new DateTimeOffset(2026, 12, 1, 4, 12, 9, TimeSpan.Zero)) with
        {
            Reporter = new Reporter { Type = ReporterType.Parent, Id = "PAR-x-1" },
        };

        // Act
        var json = JsonNode.Parse(BehaviourReportSerializer.SerializeToUtf8Bytes(report))!;

        // Assert
        json["reporter"]!.AsObject().ContainsKey("childId").ShouldBeTrue();
        json["reporter"]!["childId"].ShouldBeNull();
        json["source"]!.AsObject().ContainsKey("scenario").ShouldBeTrue();
        json["source"]!["scenario"].ShouldBeNull();
    }

    [TestMethod]
    [DataRow(0, "2026-12-01T04:12:09.000Z")]
    [DataRow(11, "2026-11-30T17:12:09.000Z")]
    public void SerializeToUtf8Bytes_ForAnyOffset_WritesUtcWithMilliseconds(int offsetHours, string expected)
    {
        // Arrange
        var report = CreateReport(new DateTimeOffset(2026, 12, 1, 4, 12, 9, TimeSpan.FromHours(offsetHours)));

        // Act
        var json = JsonNode.Parse(BehaviourReportSerializer.SerializeToUtf8Bytes(report))!;

        // Assert
        json["reported"]!.GetValue<string>().ShouldBe(expected);
    }

    [TestMethod]
    [DataRow(BehaviourEventType.GoodDeedReported, "goodDeedReported")]
    [DataRow(BehaviourEventType.NaughtyDeedReported, "naughtyDeedReported")]
    public void GetWireName_ForEventType_ReturnsCamelCaseName(BehaviourEventType eventType, string expected)
    {
        // Arrange
        // Act
        var name = BehaviourReportSerializer.GetWireName(eventType);

        // Assert
        name.ShouldBe(expected);
    }

    [TestMethod]
    [DataRow("siblingSpree", DemoScenario.SiblingSpree)]
    [DataRow("bubbleFlip", DemoScenario.BubbleFlip)]
    public void TryParseWireName_ForScenarioWireName_ReturnsScenario(string name, DemoScenario expected)
    {
        // Arrange
        // Act
        var parsed = BehaviourReportSerializer.TryParseWireName(name, out var scenario);

        // Assert
        parsed.ShouldBeTrue();
        scenario.ShouldBe(expected);
    }

    [TestMethod]
    [DataRow("SiblingSpree")]
    [DataRow("0")]
    [DataRow("retraction")]
    [DataRow(null)]
    public void TryParseWireName_ForOtherSpelling_ReturnsFalse(string? name)
    {
        // Arrange
        // Act
        var parsed = BehaviourReportSerializer.TryParseWireName(name, out _);

        // Assert
        parsed.ShouldBeFalse();
    }

    private static BehaviourReport CreateReport(DateTimeOffset reported) =>
        new()
        {
            EventId = Guid.NewGuid(),
            EventType = BehaviourEventType.GoodDeedReported,
            Reported = reported,
            CountryCode = "AU",
            Child = new ReportedChild { Id = Guid.NewGuid() },
            Reporter = new Reporter { Type = ReporterType.Teacher, Id = "TCH-x-1" },
            Behaviour = new ReportedBehaviour { Code = BehaviourCode.SharedToys, Description = "Shared toys", Severity = 2 },
            Source = new ReportSource { AppVersion = "1.0.0" },
        };
}
