using NorthPole.Hotline.Background;

namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary>
/// The current background report settings. <c>AverageEventsPerSecond</c> is the rate that the
/// delay range gives on average.
/// </summary>
public sealed record BackgroundStatus(
    bool Enabled,
    int MinDelayMilliseconds,
    int MaxDelayMilliseconds,
    double AverageEventsPerSecond
)
{
    public static BackgroundStatus From(BackgroundSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var delayRange = settings.DelayRange;
        return new BackgroundStatus(
            settings.IsEnabled,
            (int)delayRange.MinDelay.TotalMilliseconds,
            (int)delayRange.MaxDelay.TotalMilliseconds,
            Math.Round(delayRange.AverageEventsPerSecond, 3)
        );
    }
}
