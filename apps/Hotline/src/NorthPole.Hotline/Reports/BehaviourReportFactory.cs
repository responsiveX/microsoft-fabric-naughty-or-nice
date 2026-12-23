using System.Reflection;
using NorthPole.Hotline.Behaviours;
using NorthPole.Hotline.Messaging.Abstractions;

namespace NorthPole.Hotline.Reports;

/// <summary>Creates behaviour reports stamped with the current time and the configured country.</summary>
public sealed class BehaviourReportFactory
{
    private readonly TimeProvider _timeProvider;
    private readonly string _countryCode;

    public BehaviourReportFactory(TimeProvider timeProvider, string countryCode)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentException.ThrowIfNullOrWhiteSpace(countryCode);

        _timeProvider = timeProvider;
        _countryCode = countryCode;
    }

    /// <summary>
    /// The generator version in the <c>source.appVersion</c> field: the assembly's informational
    /// version without the source revision, for example <c>1.0.0</c>.
    /// </summary>
    public static string AppVersion { get; } = typeof(BehaviourReportFactory).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
        .InformationalVersion
        .Split('+')[0] ?? "0.0.0";

    /// <summary>
    /// Creates a report. The behaviour code sets the event type, the description, and the severity.
    /// </summary>
    public BehaviourReport Create(
        Guid childId,
        Reporter reporter,
        BehaviourCode behaviourCode,
        DemoScenario? scenario = null
    )
    {
        ArgumentNullException.ThrowIfNull(reporter);

        var behaviour = BehaviourCatalogue.Get(behaviourCode);
        var now = _timeProvider.GetUtcNow();

        return new BehaviourReport
        {
            // Version 7 IDs sort by creation time, which helps when reading the raw events.
            EventId = Guid.CreateVersion7(now),
            EventType = behaviour.EventType,
            Reported = now,
            CountryCode = _countryCode,
            Child = new ReportedChild { Id = childId },
            Reporter = reporter,
            Behaviour = new ReportedBehaviour
            {
                Code = behaviour.Code,
                Description = behaviour.Description,
                Severity = behaviour.Severity,
            },
            Source = new ReportSource
            {
                AppVersion = AppVersion,
                Scenario = scenario,
            },
        };
    }
}
