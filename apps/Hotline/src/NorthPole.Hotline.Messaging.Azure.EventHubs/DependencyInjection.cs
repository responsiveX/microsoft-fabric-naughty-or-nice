using Microsoft.Extensions.Configuration;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Messaging.Azure.EventHubs;

namespace Microsoft.Extensions.DependencyInjection;

public static class MessagingAzureEventHubsServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IReportPublisher"/> for Event Hubs. Reads the <c>EventHub</c> section,
    /// and needs a <see cref="Azure.Core.TokenCredential"/> registered by the application.
    /// </summary>
    public static IServiceCollection AddMessagingAzureEventHubs(
        this IServiceCollection services,
        IConfiguration configuration
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<EventHubOptions>()
            .Bind(configuration.GetSection(EventHubOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // One publisher for the app: the container disposes it at shutdown, which flushes the buffer.
        services.AddSingleton<EventHubsReportPublisher>();
        services.AddSingleton<IReportPublisher>(provider => provider.GetRequiredService<EventHubsReportPublisher>());
        services.AddSingleton<IReportPublisherMetrics>(provider => provider.GetRequiredService<EventHubsReportPublisher>());

        return services;
    }
}
