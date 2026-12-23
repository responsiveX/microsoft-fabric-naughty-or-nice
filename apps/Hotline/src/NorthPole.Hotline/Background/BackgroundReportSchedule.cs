namespace NorthPole.Hotline.Background;

/// <summary>
/// Decides when each background report is due. Each report is due a random delay from
/// <see cref="ReportDelayRange"/> after the one before it. When a send takes longer than the
/// delay, the reports that fell due meanwhile are sent together, so the average rate holds.
/// </summary>
public sealed class BackgroundReportSchedule
{
    /// <summary>
    /// The longest backlog the schedule catches up on. After a longer pause, such as an Event Hubs
    /// outage, the schedule starts again from now instead of sending a burst.
    /// </summary>
    public static readonly TimeSpan MaxBacklog = TimeSpan.FromSeconds(5);

    private readonly Random _random;
    private ReportDelayRange? _delayRange;
    private DateTimeOffset _nextDue;

    public BackgroundReportSchedule(Random random)
    {
        ArgumentNullException.ThrowIfNull(random);

        _random = random;
    }

    /// <summary>Forgets the planned report, so the next call to <see cref="TakeDue"/> plans from that time.</summary>
    public void Reset() => _delayRange = null;

    /// <summary>
    /// Returns the number of reports due at <paramref name="now"/>, and plans the next one. A new
    /// or changed delay range plans the first report one delay after <paramref name="now"/>.
    /// </summary>
    public int TakeDue(DateTimeOffset now, ReportDelayRange delayRange)
    {
        ArgumentNullException.ThrowIfNull(delayRange);

        if (delayRange != _delayRange)
        {
            _delayRange = delayRange;
            _nextDue = now + delayRange.NextDelay(_random);
            return 0;
        }

        if (now - _nextDue > MaxBacklog)
        {
            _nextDue = now;
        }

        var count = 0;
        while (_nextDue <= now)
        {
            count++;
            _nextDue += delayRange.NextDelay(_random);
        }

        return count;
    }

    /// <summary>The time from <paramref name="now"/> until the next report is due, or zero when it is already due.</summary>
    public TimeSpan TimeUntilNext(DateTimeOffset now) =>
        _delayRange is null || _nextDue <= now ? TimeSpan.Zero : _nextDue - now;
}
