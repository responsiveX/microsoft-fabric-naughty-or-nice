using Microsoft.Extensions.Logging;
using NorthPole.Hotline.Data.Abstractions;

namespace NorthPole.Hotline.Workshop;

/// <summary>Loads the Workshop API records and puts them into <see cref="WorkshopRecordsState"/>.</summary>
public sealed partial class WorkshopRecordsLoader
{
    private readonly IWorkshopRecordReader _reader;
    private readonly WorkshopRecordsState _state;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<WorkshopRecordsLoader> _logger;

    public WorkshopRecordsLoader(
        IWorkshopRecordReader reader,
        WorkshopRecordsState state,
        TimeProvider timeProvider,
        ILogger<WorkshopRecordsLoader> logger
    )
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _reader = reader;
        _state = state;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// Reads and groups the records. Returns <see langword="false"/> and records the error when
    /// the read fails or the records are not valid. Records that are already loaded stay in use.
    /// </summary>
    public async Task<bool> Load(CancellationToken cancellationToken)
    {
        try
        {
            var records = new WorkshopRecordSet(await _reader.ReadAll(cancellationToken));
            _state.Replace(records, _timeProvider.GetUtcNow());

            LogRecordsLoaded(_logger, records.Count, records.CountryCodes);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _state.RecordLoadFailure(exception.Message);

            LogRecordsLoadFailed(_logger, exception);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Loaded {RecordCount} Workshop API records for {CountryCodes}")]
    private static partial void LogRecordsLoaded(ILogger logger, int recordCount, IReadOnlyList<string> countryCodes);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to load the Workshop API records")]
    private static partial void LogRecordsLoadFailed(ILogger logger, Exception exception);
}
