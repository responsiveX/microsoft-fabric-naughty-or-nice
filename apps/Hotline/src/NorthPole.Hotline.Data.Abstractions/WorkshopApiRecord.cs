namespace NorthPole.Hotline.Data.Abstractions;

/// <summary>
/// One row of <c>WorkshopApiRecords.csv</c>, with every value exactly as the elves reported it.
/// The values are not cleaned, so a quantity can be <c>1200 gifts</c>, <c>heaps</c>, or <c>-40</c>.
/// </summary>
public sealed record WorkshopApiRecord
{
    /// <summary>The page of the Workshop API that serves the record, counted within one country.</summary>
    public required int ApiPage { get; init; }

    public required string ReportId { get; init; }

    public required string CountryCode { get; init; }

    /// <summary>The workbench, for example <c>Bench 07 - Tinsel Row</c>. Unique within a country.</summary>
    public required string WorkbenchName { get; init; }

    public required string GiftTier { get; init; }

    public required string AgeRange { get; init; }

    public required string GiftsOnHand { get; init; }

    public required string ProductionRatePerDay { get; init; }

    public required string ElvesAssigned { get; init; }

    /// <summary>When the elf reported it, as ISO 8601 text in UTC.</summary>
    public required string ReportedAt { get; init; }

    public required string ReportedBy { get; init; }
}
