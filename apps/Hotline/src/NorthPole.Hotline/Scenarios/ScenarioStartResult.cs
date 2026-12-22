namespace NorthPole.Hotline.Scenarios;

/// <summary>The outcome of a request to start a scenario.</summary>
public enum ScenarioStartResult
{
    Started,

    /// <summary>The same scenario is still sending reports.</summary>
    AlreadyInProgress,

    /// <summary>The registry has no row for a featured child that the scenario needs.</summary>
    FeaturedChildNotFound,
}
