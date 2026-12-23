using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using NorthPole.Hotline.Data.Abstractions;

namespace NorthPole.Hotline.Data.Sql;

/// <summary>Reads children from the Children's Registry in Azure SQL.</summary>
public sealed partial class SqlChildRegistry : IChildRegistry
{
    // The household sample scans Household once; give it time on a small serverless database.
    private const int CommandTimeoutSeconds = 180;

    // ORDER BY NEWID() picks households at random from the whole country. TABLESAMPLE is faster,
    // but it samples pages, so on a small or partly loaded table it can return far fewer
    // households than requested, or none.
    private const string SampleHouseholdsSql = """
        WITH SampledHousehold AS (
            SELECT TOP (@householdCount) HouseholdId, CityId
            FROM dbo.Household
            WHERE CountryCode = @countryCode
            ORDER BY NEWID()
        )
        SELECT c.ChildId, c.HouseholdId, s.CityId
        FROM SampledHousehold AS s
        JOIN dbo.Child AS c ON c.HouseholdId = s.HouseholdId;
        """;

    private const string GetChildSql = """
        SELECT c.ChildId, c.HouseholdId, h.CityId
        FROM dbo.Child AS c
        JOIN dbo.Household AS h ON h.HouseholdId = c.HouseholdId
        WHERE c.ChildId = @childId;
        """;

    // The serverless database pauses when idle. Resuming takes up to a minute, and the first
    // connection fails with a transient error until then, so retry for about two minutes.
    private static readonly SqlRetryLogicBaseProvider RetryProvider =
        SqlConfigurableRetryFactory.CreateExponentialRetryProvider(new SqlRetryLogicOption
        {
            NumberOfTries = 6,
            DeltaTime = TimeSpan.FromSeconds(5),
            MaxTimeInterval = TimeSpan.FromSeconds(45),
        });

    private readonly string _connectionString;
    private readonly ILogger<SqlChildRegistry> _logger;

    public SqlChildRegistry(string connectionString, ILogger<SqlChildRegistry> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentNullException.ThrowIfNull(logger);

        _connectionString = connectionString;
        _logger = logger;
    }

    public async Task<IReadOnlyList<RegistryChild>> SampleHouseholds(
        string countryCode,
        int householdCount,
        CancellationToken cancellationToken
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(countryCode);
        ArgumentOutOfRangeException.ThrowIfLessThan(householdCount, 1);

        await using var connection = await Open(cancellationToken);
        await using var command = CreateCommand(connection, SampleHouseholdsSql);
        command.Parameters.Add("@householdCount", SqlDbType.Int).Value = householdCount;
        command.Parameters.Add("@countryCode", SqlDbType.Char, 2).Value = countryCode;

        var children = await ReadChildren(command, cancellationToken);

        LogHouseholdsSampled(_logger, children.Count, householdCount, countryCode);

        return children;
    }

    public async Task<RegistryChild?> GetChild(Guid childId, CancellationToken cancellationToken)
    {
        await using var connection = await Open(cancellationToken);
        await using var command = CreateCommand(connection, GetChildSql);
        command.Parameters.Add("@childId", SqlDbType.UniqueIdentifier).Value = childId;

        var children = await ReadChildren(command, cancellationToken);

        return children.Count == 0
            ? null
            : children[0];
    }

    private async Task<SqlConnection> Open(CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(_connectionString) { RetryLogicProvider = RetryProvider };
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static SqlCommand CreateCommand(SqlConnection connection, string sql) =>
        new(sql, connection)
        {
            CommandTimeout = CommandTimeoutSeconds,
            RetryLogicProvider = RetryProvider,
        };

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Sampled {ChildCount} children from up to {HouseholdCount} households in {CountryCode}"
    )]
    private static partial void LogHouseholdsSampled(
        ILogger logger,
        int childCount,
        int householdCount,
        string countryCode
    );

    private static async Task<List<RegistryChild>> ReadChildren(SqlCommand command, CancellationToken cancellationToken)
    {
        var children = new List<RegistryChild>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            children.Add(new RegistryChild(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2)));
        }

        return children;
    }
}
