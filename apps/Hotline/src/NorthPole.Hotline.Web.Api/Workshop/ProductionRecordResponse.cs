using System.Text.Json.Nodes;

namespace NorthPole.Hotline.Web.Api.Workshop;

/// <summary>
/// One production report, exactly as the elves sent it. A quantity is a JSON number when it is a
/// plain integer, <see langword="null"/> when it is empty, and a string otherwise, such as
/// <c>"1200 gifts"</c> or <c>"heaps"</c>.
/// </summary>
public sealed record ProductionRecordResponse(
    string ReportId,
    string CountryCode,
    string WorkbenchName,
    string GiftTier,
    string AgeRange,
    JsonNode? GiftsOnHand,
    JsonNode? ProductionRatePerDay,
    JsonNode? ElvesAssigned,
    string ReportedAt,
    string ReportedBy
);
