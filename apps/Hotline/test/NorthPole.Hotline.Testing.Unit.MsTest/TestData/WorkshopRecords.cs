using NorthPole.Hotline.Data.Abstractions;

namespace NorthPole.Hotline.Testing.Unit.MsTest.TestData;

/// <summary>Builds raw Workshop API records for the Workshop tests.</summary>
internal static class WorkshopRecords
{
    /// <summary>Creates one record. The report ID names the country, page, and position, for example <c>AU-2-3</c>.</summary>
    public static WorkshopApiRecord Create(string countryCode, int apiPage, int position) =>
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

    /// <summary>Creates the records of one country, with the given number of records on each page, in page order.</summary>
    public static IReadOnlyList<WorkshopApiRecord> CreateCountry(string countryCode, params int[] recordsPerPage) =>
        recordsPerPage
            .SelectMany((count, index) => Enumerable.Range(1, count).Select(position => Create(countryCode, index + 1, position)))
            .ToArray();
}
