using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Web.Api.Children;
using NorthPole.Hotline.Web.Api.Reports;
using NorthPole.Hotline.Web.Api.Workshop;
using NorthPole.Hotline.Workshop;

namespace NorthPole.Hotline.Testing.Integration.MsTest.WebApi;

/// <summary>
/// Runs the web app in memory with mocks for the registry and Event Hubs, and without the timers,
/// so endpoint tests need no Azure resources and send no reports.
/// </summary>
internal sealed class HotlineApplicationFactory : WebApplicationFactory<Program>
{
    /// <summary>
    /// The settings of appsettings.json that the tests expect, which appsettings.Development.json
    /// changes for a local run: there the background reports are off, so that a local run doesn't
    /// add to the reports of the web app in Azure.
    /// </summary>
    private static readonly Dictionary<string, string?> DefaultSettings = new()
    {
        ["Hotline:BackgroundEnabled"] = "true",
    };

    private readonly IReadOnlyDictionary<string, string?> _settings;

    /// <param name="settings">Extra settings, for example <c>WorkshopApi:OutageMessage</c>.</param>
    public HotlineApplicationFactory(IReadOnlyDictionary<string, string?>? settings = null)
    {
        _settings = settings ?? new Dictionary<string, string?>();
    }

    public Mock<IChildRegistry> Registry { get; } = new();

    /// <summary>
    /// The Workshop records. The loader service doesn't run in tests, so a test loads them by
    /// putting a record set into <see cref="WorkshopRecordsState"/>.
    /// </summary>
    public WorkshopRecordsState WorkshopState => Services.GetRequiredService<WorkshopRecordsState>();

    public Mock<IReportPublisherMetrics> PublisherMetrics { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Development has the registry and Event Hubs settings that the registrations read.
        // The values here come last, so they also override a value in the developer's user secrets.
        builder.UseEnvironment(Environments.Development);
        builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(DefaultSettings).AddInMemoryCollection(_settings));

        builder.ConfigureTestServices(services =>
        {
            RemoveHostedService<ChildPoolService>(services);
            RemoveHostedService<BackgroundReportService>(services);
            RemoveHostedService<ScenarioReportService>(services);
            RemoveHostedService<WorkshopRecordsService>(services);

            services.RemoveAll<IWorkshopRecordReader>();
            services.AddSingleton(Mock.Of<IWorkshopRecordReader>());

            services.RemoveAll<IChildRegistry>();
            services.AddSingleton(Registry.Object);
            services.RemoveAll<IReportPublisher>();
            services.AddSingleton(Mock.Of<IReportPublisher>());
            services.RemoveAll<IReportPublisherMetrics>();
            services.AddSingleton(PublisherMetrics.Object);
        });
    }

    private static void RemoveHostedService<THostedService>(IServiceCollection services)
        where THostedService : IHostedService
    {
        var descriptor = services.Single(d =>
            d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(THostedService)
        );
        services.Remove(descriptor);
    }
}
