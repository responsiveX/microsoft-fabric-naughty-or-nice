using Azure.Core;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Options;
using NorthPole.Hotline.Data.Abstractions;

namespace NorthPole.Hotline.Data.Azure.Blobs;

/// <summary>Reads the Workshop API records from <c>WorkshopApiRecords.csv</c> in Blob Storage.</summary>
public sealed class BlobWorkshopRecordReader : IWorkshopRecordReader
{
    private readonly BlobClient _blob;

    public BlobWorkshopRecordReader(IOptions<WorkshopRecordsBlobOptions> options, TokenCredential credential)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(credential);

        var settings = options.Value;
        var containerUri =
            settings.RecordsContainerUri
            ?? throw new InvalidOperationException(
                $"{WorkshopRecordsBlobOptions.SectionName}:{nameof(WorkshopRecordsBlobOptions.RecordsContainerUri)} is not set."
            );
        _blob = new BlobContainerClient(containerUri, credential).GetBlobClient(settings.RecordsBlobName);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidDataException">The file is not in the expected format.</exception>
    public async Task<IReadOnlyList<WorkshopApiRecord>> ReadAll(CancellationToken cancellationToken)
    {
        // The file is about 200 KB, so download it whole instead of parsing a network stream.
        var download = await _blob.DownloadContentAsync(cancellationToken);
        using var csv = download.Value.Content.ToStream();

        return WorkshopRecordsCsvParser.Parse(csv);
    }
}
