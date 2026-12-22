using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NorthPole.Hotline;
using NorthPole.Hotline.Background;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Reports;
using NorthPole.Hotline.Scenarios;
using NorthPole.Hotline.Workshop;

namespace Microsoft.Extensions.DependencyInjection;

public static class HotlineServiceCollectionExtensions
{
    /// <summary>
    /// Registers the report generation, the scenarios, and the state they share. Reads and
    /// validates the <c>Hotline</c> section. The application also registers an
    /// <c>IChildRegistry</c> and an <c>IReportPublisher</c>.
    /// </summary>
    public static IServiceCollection AddHotline(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<HotlineOptions>()
            .Bind(configuration.GetSection(HotlineOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                options => IsValid(options.SiblingSpree) && IsValid(options.BubbleFlip),
                "Hotline:SiblingSpree or Hotline:BubbleFlip has a value out of range."
            )
            .Validate(
                options => options.MinDelayMilliseconds <= options.MaxDelayMilliseconds,
                "Hotline:MinDelayMilliseconds must not be greater than Hotline:MaxDelayMilliseconds."
            )
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton(provider => new BehaviourReportFactory(
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<IOptions<HotlineOptions>>().Value.CountryCode
        ));
        services.AddSingleton(provider => new BackgroundReportGenerator(
            provider.GetRequiredService<BehaviourReportFactory>(),
            Random.Shared
        ));
        services.AddSingleton(_ => new BackgroundReportSchedule(Random.Shared));
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<HotlineOptions>>().Value;
            return new BackgroundSettings(
                options.BackgroundEnabled,
                ReportDelayRange.FromMilliseconds(options.MinDelayMilliseconds, options.MaxDelayMilliseconds)
            );
        });

        services.AddSingleton<ChildPoolState>();
        services.AddSingleton<ChildPoolLoader>();
        services.AddSingleton<ScenarioRunner>();
        services.AddSingleton<ScenarioLauncher>();
        services.AddSingleton<ReportDispatcher>();

        return services;
    }

    /// <summary>
    /// Registers the Workshop API records and their loader. The application also registers an
    /// <c>IWorkshopRecordReader</c>.
    /// </summary>
    public static IServiceCollection AddWorkshopRecords(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<WorkshopRecordsState>();
        services.AddSingleton<WorkshopRecordsLoader>();

        return services;
    }

    private static bool IsValid(object options) =>
        Validator.TryValidateObject(options, new ValidationContext(options), null, validateAllProperties: true);
}
