namespace NorthPole.Hotline.Data.Abstractions;

/// <summary>Reads the raw Workshop API records.</summary>
public interface IWorkshopRecordReader
{
    /// <summary>Returns every record, in the order of the file.</summary>
    Task<IReadOnlyList<WorkshopApiRecord>> ReadAll(CancellationToken cancellationToken);
}
