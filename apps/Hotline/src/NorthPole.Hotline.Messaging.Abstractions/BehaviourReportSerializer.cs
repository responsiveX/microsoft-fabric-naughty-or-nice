using System.Text.Json;

namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>Serializes behaviour reports in the event schema.</summary>
public static class BehaviourReportSerializer
{
    /// <summary>Returns the report as UTF-8 JSON, which is the body of the Event Hubs message.</summary>
    public static byte[] SerializeToUtf8Bytes(BehaviourReport report) =>
        JsonSerializer.SerializeToUtf8Bytes(report, BehaviourReportJsonContext.Default.BehaviourReport);

    /// <summary>Returns the event type as the body writes it, for example <c>goodDeedReported</c>.</summary>
    public static string GetWireName(BehaviourEventType eventType) =>
        JsonSerializer.SerializeToElement(eventType, BehaviourReportJsonContext.Default.BehaviourEventType).GetString()!;

    /// <summary>Returns the scenario as the body writes it, for example <c>siblingSpree</c>.</summary>
    public static string GetWireName(DemoScenario scenario) =>
        JsonSerializer.SerializeToElement(scenario, BehaviourReportJsonContext.Default.DemoScenario).GetString()!;

    /// <summary>
    /// Finds the scenario with this wire name, for example <c>siblingSpree</c>. The match is exact,
    /// so numbers and other spellings are rejected.
    /// </summary>
    public static bool TryParseWireName(string? name, out DemoScenario scenario)
    {
        foreach (var candidate in Enum.GetValues<DemoScenario>())
        {
            if (string.Equals(GetWireName(candidate), name, StringComparison.Ordinal))
            {
                scenario = candidate;
                return true;
            }
        }

        scenario = default;
        return false;
    }
}
