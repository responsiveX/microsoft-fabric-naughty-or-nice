using Microsoft.Extensions.Options;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Messaging.Abstractions;

namespace NorthPole.Hotline.Scenarios;

/// <summary>Builds a scenario's plan from the settings and the registry, and starts it.</summary>
public sealed class ScenarioLauncher
{
    private readonly ScenarioRunner _runner;
    private readonly IChildRegistry _registry;
    private readonly HotlineOptions _options;

    public ScenarioLauncher(ScenarioRunner runner, IChildRegistry registry, IOptions<HotlineOptions> options)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(options);

        _runner = runner;
        _registry = registry;
        _options = options.Value;
    }

    public async Task<ScenarioStartResult> Start(DemoScenario scenario, CancellationToken cancellationToken)
    {
        IReadOnlyList<PlannedReport> plan;

        switch (scenario)
        {
            case DemoScenario.SiblingSpree:
                plan = SiblingSpreePlan.Create(
                    _options.SiblingSpree.ReportCount,
                    TimeSpan.FromMinutes(_options.SiblingSpree.DurationMinutes)
                );
                break;

            case DemoScenario.BubbleFlip:
                // The teacher's reporter ID needs the city of Little Timmy's household.
                var littleTimmy = await _registry.GetChild(FeaturedChildren.LittleTimmyId, cancellationToken);
                if (littleTimmy is null)
                {
                    return ScenarioStartResult.FeaturedChildNotFound;
                }

                plan = BubbleFlipPlan.Create(
                    littleTimmy.CityId,
                    TimeSpan.FromMinutes(_options.BubbleFlip.FlipBackDelayMinutes)
                );
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "The scenario has no plan.");
        }

        return _runner.Start(scenario, plan)
            ? ScenarioStartResult.Started
            : ScenarioStartResult.AlreadyInProgress;
    }
}
