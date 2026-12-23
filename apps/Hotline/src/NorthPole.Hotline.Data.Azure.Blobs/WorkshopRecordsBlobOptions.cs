using System.ComponentModel.DataAnnotations;

namespace NorthPole.Hotline.Data.Azure.Blobs;

/// <summary>Settings from the <c>WorkshopApi</c> configuration section (<c>WorkshopApi__*</c> app settings).</summary>
public sealed class WorkshopRecordsBlobOptions
{
    public const string SectionName = "WorkshopApi";

    /// <summary>The container that holds the records, for example <c>https://&lt;storageAccountName&gt;.blob.core.windows.net/workshop-api</c>.</summary>
    [Required]
    public Uri? RecordsContainerUri { get; set; }

    /// <summary>The records file in the container.</summary>
    [Required]
    public string RecordsBlobName { get; set; } = "WorkshopApiRecords.csv";
}
