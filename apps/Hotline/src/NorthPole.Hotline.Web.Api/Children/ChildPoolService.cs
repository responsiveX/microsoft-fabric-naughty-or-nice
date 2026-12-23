using NorthPole.Hotline.Children;

namespace NorthPole.Hotline.Web.Api.Children;

/// <summary>
/// At startup and every minute: loads the child pool when it is due. Until the first load
/// succeeds, that is every minute, so the app recovers once the registry is reachable.
/// </summary>
public sealed class ChildPoolService : BackgroundService
{
    /// <summary>The time between two checks of whether a load is due.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);

    private readonly ChildPoolLoader _loader;
    private readonly TimeProvider _timeProvider;

    public ChildPoolService(ChildPoolLoader loader, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(loader);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _loader = loader;
        _timeProvider = timeProvider;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The timer starts before the first load, so a slow first load (the serverless database
        // resuming) does not push the next check out by its duration.
        using var timer = new PeriodicTimer(CheckInterval, _timeProvider);

        do
        {
            // Load logs a failure and keeps the current pool; it throws only when cancelled.
            if (_loader.IsRefreshDue())
            {
                await _loader.Load(stoppingToken);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
