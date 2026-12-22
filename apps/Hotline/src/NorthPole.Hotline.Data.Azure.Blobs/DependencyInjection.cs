using Microsoft.Extensions.Configuration;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Data.Azure.Blobs;

namespace Microsoft.Extensions.DependencyInjection;

public static class DataAzureBlobsServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IWorkshopRecordReader"/> for Blob Storage. Reads the <c>WorkshopApi</c>
    /// section, and needs a <see cref="Azure.Core.TokenCredential"/> registered by the application.
    /// A missing <c>WorkshopApi:RecordsContainerUri</c> stops the app at startup.
    /// </summary>
    public static IServiceCollection AddDataAzureBlobs(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<WorkshopRecordsBlobOptions>()
            .Bind(configuration.GetSection(WorkshopRecordsBlobOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<IWorkshopRecordReader, BlobWorkshopRecordReader>();

        return services;
    }
}
