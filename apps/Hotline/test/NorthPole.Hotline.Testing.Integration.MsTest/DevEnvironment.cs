using Microsoft.Extensions.Configuration;

namespace NorthPole.Hotline.Testing.Integration.MsTest;

/// <summary>
/// Settings for the dev Azure resources, from the same environment variables that the web
/// app reads: <c>ConnectionStrings__Registry</c>, <c>EventHub__FullyQualifiedNamespace</c>,
/// <c>EventHub__Name</c>, and <c>WorkshopApi__RecordsContainerUri</c>. Sign in with <c>az login</c>
/// first; the tests use your Entra account. <c>WorkshopRecordsCsvPath</c> is the path of a
/// generated <c>WorkshopApiRecords.csv</c>, for the test that pages through the real records.
/// </summary>
internal static class DevEnvironment
{
    public static IConfiguration Configuration { get; } = new ConfigurationBuilder()
        .AddEnvironmentVariables()
        .Build();

    /// <summary>Marks the test inconclusive when a required setting is missing, instead of failing it.</summary>
    public static string GetRequired(string key)
    {
        var value = Configuration[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            Assert.Inconclusive($"Set the {key.Replace(":", "__", StringComparison.Ordinal)} environment variable to run this test against Azure.");
        }

        return value!;
    }
}
