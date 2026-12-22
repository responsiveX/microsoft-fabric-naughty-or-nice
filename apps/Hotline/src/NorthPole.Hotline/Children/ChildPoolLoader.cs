using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NorthPole.Hotline.Data.Abstractions;

namespace NorthPole.Hotline.Children;

/// <summary>Loads the child pool from the registry, and decides when a refresh is due.</summary>
public sealed partial class ChildPoolLoader
{
    private readonly IChildRegistry _registry;
    private readonly ChildPoolState _state;
    private readonly HotlineOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ChildPoolLoader> _logger;

    public ChildPoolLoader(
        IChildRegistry registry,
        ChildPoolState state,
        IOptions<HotlineOptions> options,
        TimeProvider timeProvider,
        ILogger<ChildPoolLoader> logger
    )
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _registry = registry;
        _state = state;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// Returns <see langword="true"/> before the first successful load, and when the refresh
    /// interval has passed. With <see cref="HotlineOptions.PoolRefreshMinutes"/> at 0, a loaded
    /// pool is never refreshed, so the serverless database can pause.
    /// </summary>
    public bool IsRefreshDue()
    {
        if (_state.Loaded is not { } loaded)
        {
            return true;
        }

        return _options.PoolRefreshMinutes > 0
            && _timeProvider.GetUtcNow() - loaded >= TimeSpan.FromMinutes(_options.PoolRefreshMinutes);
    }

    /// <summary>
    /// Loads a new pool. Returns <see langword="false"/> and keeps the current pool when the
    /// registry fails, so background reports continue with the old children.
    /// </summary>
    public async Task<bool> Load(CancellationToken cancellationToken)
    {
        try
        {
            var children = await _registry.SampleHouseholds(
                _options.CountryCode,
                _options.HouseholdPoolSize,
                cancellationToken
            );
            var pool = new ChildPool(children);
            _state.Replace(pool, _timeProvider.GetUtcNow());

            LogPoolLoaded(_logger, pool.Count, _options.CountryCode);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogPoolLoadFailed(_logger, exception, _state.Pool.Count);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Loaded child pool of {ChildCount} children in {CountryCode}")]
    private static partial void LogPoolLoaded(ILogger logger, int childCount, string countryCode);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to load child pool, keeping current pool of {ChildCount} children")]
    private static partial void LogPoolLoadFailed(ILogger logger, Exception exception, int childCount);
}
