using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace NorthPole.Hotline.Workshop;

/// <summary>A request for one page of production records, read from the query string.</summary>
public sealed record ProductionPageQuery(string CountryCode, int Page)
{
    /// <summary>
    /// Reads the <c>countryCode</c> and <c>page</c> query values. A missing page is page 1. On
    /// <see langword="false"/>, <paramref name="errors"/> has the problems, keyed by query name.
    /// </summary>
    public static bool TryParse(
        string? countryCode,
        string? page,
        [NotNullWhen(true)] out ProductionPageQuery? query,
        out IReadOnlyDictionary<string, string[]> errors
    )
    {
        var problems = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(countryCode))
        {
            problems["countryCode"] = ["The countryCode query value is required, for example countryCode=AU."];
        }

        var pageNumber = 1;
        if (
            page is not null
            && (
                !int.TryParse(page, NumberStyles.None, CultureInfo.InvariantCulture, out pageNumber)
                || pageNumber < 1
            )
        )
        {
            problems["page"] = ["The page query value must be a whole number of 1 or more."];
        }

        errors = problems;
        query = problems.Count == 0 ? new ProductionPageQuery(countryCode!, pageNumber) : null;
        return query is not null;
    }
}
