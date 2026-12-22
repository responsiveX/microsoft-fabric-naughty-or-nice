using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Data.Sql;

namespace Microsoft.Extensions.DependencyInjection;

public static class DataSqlServiceCollectionExtensions
{
    /// <summary>The name of the connection string for the Children's Registry.</summary>
    public const string ConnectionStringName = "Registry";

    /// <summary>
    /// Registers <see cref="IChildRegistry"/> for the Children's Registry in Azure SQL. Reads the
    /// <c>Registry</c> connection string.
    /// </summary>
    /// <exception cref="InvalidOperationException">The connection string is not set.</exception>
    public static IServiceCollection AddDataSql(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"The connection string ConnectionStrings:{ConnectionStringName} is not set."
            );
        }

        services.AddSingleton<IChildRegistry>(provider => new SqlChildRegistry(
            connectionString,
            provider.GetRequiredService<ILogger<SqlChildRegistry>>()
        ));

        return services;
    }
}
