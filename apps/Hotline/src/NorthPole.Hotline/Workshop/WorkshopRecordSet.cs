using NorthPole.Hotline.Data.Abstractions;

namespace NorthPole.Hotline.Workshop;

/// <summary>
/// The Workshop API records, grouped by country and then by page, in file order. It does not
/// change after it is built, so requests can read it from many threads.
/// </summary>
public sealed class WorkshopRecordSet
{
    private readonly Dictionary<string, CountryPages> _countries;

    /// <summary>Groups the records. Each country's pages must start at 1 and must not skip or go back.</summary>
    /// <exception cref="InvalidDataException">A record has no country or is on the wrong page.</exception>
    public WorkshopRecordSet(IEnumerable<WorkshopApiRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);

        var pagesByCountry = new Dictionary<string, List<List<WorkshopApiRecord>>>(StringComparer.OrdinalIgnoreCase);
        var count = 0;
        foreach (var record in records)
        {
            ArgumentNullException.ThrowIfNull(record, nameof(records));
            count++;

            if (string.IsNullOrWhiteSpace(record.CountryCode))
            {
                throw new InvalidDataException($"Workshop record {record.ReportId} has no country code.");
            }

            if (!pagesByCountry.TryGetValue(record.CountryCode, out var pages))
            {
                pages = [];
                pagesByCountry.Add(record.CountryCode, pages);
            }

            if (record.ApiPage == pages.Count + 1)
            {
                pages.Add([]);
            }
            else if (pages.Count == 0 || record.ApiPage != pages.Count)
            {
                throw new InvalidDataException(
                    $"Workshop record {record.ReportId} is on page {record.ApiPage}, but the last page for "
                        + $"{record.CountryCode} is {pages.Count}. Pages must start at 1 and must not skip or go back."
                );
            }

            pages[^1].Add(record);
        }

        _countries = pagesByCountry.ToDictionary(
            entry => entry.Key,
            entry => new CountryPages(entry.Value[0][0].CountryCode, entry.Value.Select(page => page.ToArray()).ToArray()),
            StringComparer.OrdinalIgnoreCase
        );
        Count = count;
        CountryCodes = _countries.Values.Select(country => country.CountryCode).Order(StringComparer.Ordinal).ToArray();
    }

    public static WorkshopRecordSet Empty { get; } = new([]);

    /// <summary>The number of records in every country.</summary>
    public int Count { get; }

    /// <summary>The countries that have records, as the records spell them.</summary>
    public IReadOnlyList<string> CountryCodes { get; }

    /// <summary>
    /// Returns one page for a country. The country code is not case-sensitive. A country with no
    /// records has 0 pages, and a page past the last page has no records.
    /// </summary>
    public ProductionPage GetPage(string countryCode, int page)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(countryCode);
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);

        if (!_countries.TryGetValue(countryCode, out var country))
        {
            return new ProductionPage(countryCode, page, PageSize: 0, TotalPages: 0, TotalRecords: 0, Records: []);
        }

        var records = page <= country.Pages.Length ? country.Pages[page - 1] : [];
        return new ProductionPage(
            country.CountryCode,
            page,
            country.PageSize,
            country.Pages.Length,
            country.TotalRecords,
            records
        );
    }

    private sealed class CountryPages(string countryCode, WorkshopApiRecord[][] pages)
    {
        public string CountryCode { get; } = countryCode;

        public WorkshopApiRecord[][] Pages { get; } = pages;

        /// <summary>The size of a full page: the largest page, because only the last page is short.</summary>
        public int PageSize { get; } = pages.Max(page => page.Length);

        public int TotalRecords { get; } = pages.Sum(page => page.Length);
    }
}
