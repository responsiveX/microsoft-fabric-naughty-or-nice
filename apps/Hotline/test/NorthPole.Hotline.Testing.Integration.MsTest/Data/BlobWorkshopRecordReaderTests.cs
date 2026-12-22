using Azure.Identity;
using Microsoft.Extensions.Options;
using NorthPole.Hotline.Data.Azure.Blobs;
using NorthPole.Hotline.Workshop;
using Shouldly;

namespace NorthPole.Hotline.Testing.Integration.MsTest.Data;

[TestClass]
public class BlobWorkshopRecordReaderTests(TestContext testContext)
{
    private CancellationToken CancellationToken => testContext.CancellationToken;

    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public async Task ReadAll_ForDevContainer_ReturnsRecordsWithValidPages()
    {
        // Arrange
        var options = Options.Create(new WorkshopRecordsBlobOptions
        {
            RecordsContainerUri = new Uri(DevEnvironment.GetRequired("WorkshopApi:RecordsContainerUri")),
        });
        var subject = new BlobWorkshopRecordReader(options, new AzureCliCredential());

        // Act
        var records = await subject.ReadAll(CancellationToken);

        // Assert
        records.ShouldNotBeEmpty();
        new WorkshopRecordSet(records).CountryCodes.ShouldContain("AU");
    }
}
