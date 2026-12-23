namespace NorthPole.Hotline.Background;

/// <summary>
/// The range of the random delay between two background reports. The average rate is one report
/// for each <c>(MinDelay + MaxDelay) / 2</c>.
/// </summary>
public sealed record ReportDelayRange
{
    /// <summary>The shortest delay the range accepts. A zero delay would never let time pass.</summary>
    public static readonly TimeSpan MinAllowedDelay = TimeSpan.FromMilliseconds(1);

    /// <summary>The longest delay the range accepts.</summary>
    public static readonly TimeSpan MaxAllowedDelay = TimeSpan.FromHours(1);

    /// <exception cref="ArgumentOutOfRangeException">
    /// A delay is outside <see cref="MinAllowedDelay"/> to <see cref="MaxAllowedDelay"/>, or
    /// <paramref name="minDelay"/> is greater than <paramref name="maxDelay"/>.
    /// </exception>
    public ReportDelayRange(TimeSpan minDelay, TimeSpan maxDelay)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minDelay, MinAllowedDelay);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxDelay, MaxAllowedDelay);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minDelay, maxDelay);

        MinDelay = minDelay;
        MaxDelay = maxDelay;
    }

    public TimeSpan MinDelay { get; }

    public TimeSpan MaxDelay { get; }

    /// <summary>The average number of reports each second that the range gives.</summary>
    public double AverageEventsPerSecond => 2 / (MinDelay + MaxDelay).TotalSeconds;

    /// <summary>Creates a range from whole milliseconds.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The range is not valid.</exception>
    public static ReportDelayRange FromMilliseconds(int minDelayMilliseconds, int maxDelayMilliseconds) =>
        new(TimeSpan.FromMilliseconds(minDelayMilliseconds), TimeSpan.FromMilliseconds(maxDelayMilliseconds));

    /// <summary>Returns a random delay from <see cref="MinDelay"/> to <see cref="MaxDelay"/>, uniformly distributed.</summary>
    public TimeSpan NextDelay(Random random)
    {
        ArgumentNullException.ThrowIfNull(random);

        return MinDelay + ((MaxDelay - MinDelay) * random.NextDouble());
    }
}
