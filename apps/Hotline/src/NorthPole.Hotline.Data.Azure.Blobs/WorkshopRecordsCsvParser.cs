using System.Globalization;
using System.Text;
using Microsoft.VisualBasic.FileIO;
using NorthPole.Hotline.Data.Abstractions;

namespace NorthPole.Hotline.Data.Azure.Blobs;

/// <summary>
/// Reads <c>WorkshopApiRecords.csv</c>. The columns are found by name in the header row, so their
/// order doesn't matter and extra columns are ignored. Values are kept exactly as written,
/// including leading and trailing spaces.
/// </summary>
public static class WorkshopRecordsCsvParser
{
    private static readonly string[] Columns =
    [
        "ApiPage",
        "ReportId",
        "CountryCode",
        "WorkbenchName",
        "GiftTier",
        "AgeRange",
        "GiftsOnHand",
        "ProductionRatePerDay",
        "ElvesAssigned",
        "ReportedAt",
        "ReportedBy",
    ];

    /// <exception cref="InvalidDataException">
    /// The file is empty, a column is missing, a row has the wrong number of fields, or an
    /// <c>ApiPage</c> is not a whole number.
    /// </exception>
    public static IReadOnlyList<WorkshopApiRecord> Parse(Stream csv)
    {
        ArgumentNullException.ThrowIfNull(csv);

        using var parser = new TextFieldParser(csv, Encoding.UTF8, detectEncoding: true)
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false,
        };
        parser.SetDelimiters(",");

        var header = parser.ReadFields() ?? throw new InvalidDataException("The Workshop records file is empty.");
        var index = ReadHeader(header);

        var records = new List<WorkshopApiRecord>();
        while (!parser.EndOfData)
        {
            var lineNumber = parser.LineNumber;
            string[] fields;
            try
            {
                fields = parser.ReadFields() ?? [];
            }
            catch (MalformedLineException exception)
            {
                throw new InvalidDataException(
                    $"Line {exception.LineNumber} of the Workshop records file is not valid CSV.",
                    exception
                );
            }

            if (fields.Length != header.Length)
            {
                throw new InvalidDataException(
                    $"Line {lineNumber} of the Workshop records file has {fields.Length} fields, but the header has {header.Length}."
                );
            }

            records.Add(ReadRecord(fields, index, lineNumber));
        }

        return records;
    }

    private static Dictionary<string, int> ReadHeader(string[] header)
    {
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var position = 0; position < header.Length; position++)
        {
            // The first column can carry a byte order mark if the file was saved with one.
            index.TryAdd(header[position].TrimStart('﻿'), position);
        }

        var missing = Columns.Where(column => !index.ContainsKey(column)).ToArray();
        if (missing.Length > 0)
        {
            throw new InvalidDataException(
                $"The Workshop records file has no {string.Join(", ", missing)} column. "
                    + $"The header row must have {string.Join(", ", Columns)}."
            );
        }

        return index;
    }

    private static WorkshopApiRecord ReadRecord(string[] fields, Dictionary<string, int> index, long lineNumber)
    {
        var apiPage = fields[index["ApiPage"]];
        if (!int.TryParse(apiPage, NumberStyles.None, CultureInfo.InvariantCulture, out var page))
        {
            throw new InvalidDataException(
                $"Line {lineNumber} of the Workshop records file has ApiPage '{apiPage}', which is not a whole number."
            );
        }

        return new WorkshopApiRecord
        {
            ApiPage = page,
            ReportId = fields[index["ReportId"]],
            CountryCode = fields[index["CountryCode"]],
            WorkbenchName = fields[index["WorkbenchName"]],
            GiftTier = fields[index["GiftTier"]],
            AgeRange = fields[index["AgeRange"]],
            GiftsOnHand = fields[index["GiftsOnHand"]],
            ProductionRatePerDay = fields[index["ProductionRatePerDay"]],
            ElvesAssigned = fields[index["ElvesAssigned"]],
            ReportedAt = fields[index["ReportedAt"]],
            ReportedBy = fields[index["ReportedBy"]],
        };
    }
}
