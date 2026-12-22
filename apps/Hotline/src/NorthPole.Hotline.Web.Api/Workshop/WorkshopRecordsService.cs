using NorthPole.Hotline.Workshop;

namespace NorthPole.Hotline.Web.Api.Workshop;

/// <summary>
/// Loads the Workshop API records at startup, and every minute after that until a load succeeds.
/// It then stops: a new upload takes effect when the app restarts.
/// </summary>
public sealed class WorkshopRecordsService : BackgroundService
{
    /// <summary>The time between two load attempts while the records can't be read.</summary>
    public static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(1);

    private readonly WorkshopRecordsLoader _loader;
    private readonly TimeProvider _timeProvider;

    public WorkshopRecordsService(WorkshopRecordsLoader loader, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(loader);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _loader = loader;
        _timeProvider = timeProvider;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(RetryInterval, _timeProvider);

        do
        {
            // Load logs a failure and records it for GET /api/status; it throws only when cancelled.
            if (await _loader.Load(stoppingToken))
            {
                return;
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
