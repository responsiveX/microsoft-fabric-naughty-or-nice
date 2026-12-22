using Azure.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NorthPole.Hotline.Background;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Data.Abstractions;
using NorthPole.Hotline.Messaging.Azure.EventHubs;
using NorthPole.Hotline.Reports;
using Shouldly;

namespace NorthPole.Hotline.Testing.Integration.MsTest.Messaging;

[TestClass]
public class EventHubsReportPublisherTests(TestContext testContext)
{
    private const int ReportCount = 5;

    private CancellationToken CancellationToken => testContext.CancellationToken;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public async Task Publish_ForBackgroundReports_SendsEveryReport()
    {
        // Arrange
        var options = Options.Create(new EventHubOptions
        {
            FullyQualifiedNamespace = DevEnvironment.GetRequired("EventHub:FullyQualifiedNamespace"),
            Name = DevEnvironment.GetRequired("EventHub:Name"),
        });

        // Made-up children keep this test independent of the registry. Fabric's validation
        // rejects reports about children that are not in the Child table.
        var pool = new ChildPool(Enumerable
            .Range(0, 10)
            .Select(_ => new RegistryChild(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())));
        var generator = new BackgroundReportGenerator(new BehaviourReportFactory(TimeProvider.System, "AU"), Random.Shared);
        var reports = generator.Generate(pool, ReportCount, goodDeedShare: 0.7, invalidSiblingShare: 0.1);
        var subject = new EventHubsReportPublisher(options, new AzureCliCredential(), NullLogger<EventHubsReportPublisher>.Instance);

        // Act
        await subject.Publish(reports, CancellationToken);
        await subject.DisposeAsync();

        // Assert
        subject.SentEventCount.ShouldBe(ReportCount);
        subject.FailedEventCount.ShouldBe(0);
    }
}
