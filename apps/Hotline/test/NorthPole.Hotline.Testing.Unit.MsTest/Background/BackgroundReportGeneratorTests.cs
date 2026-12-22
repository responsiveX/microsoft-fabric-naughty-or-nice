using Microsoft.Extensions.Time.Testing;
using NorthPole.Hotline.Background;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Messaging.Abstractions;
using NorthPole.Hotline.Reports;
using NorthPole.Hotline.Testing.Unit.MsTest.TestData;
using Shouldly;

namespace NorthPole.Hotline.Testing.Unit.MsTest.Background;

[TestClass]
public class BackgroundReportGeneratorTests
{
    private const int ReportCount = 100_000;
    private const double Tolerance = 0.01;

    [TestMethod]
    public void Generate_For100000Reports_MatchesGoodDeedShare()
    {
        // Arrange
        var subject = CreateSubject();
        var pool = new ChildPool(ChildPools.CreateChildren(householdCount: 500, childrenPerHousehold: 2));

        // Act
        var reports = subject.Generate(pool, ReportCount, goodDeedShare: 0.7, invalidSiblingShare: 0.1);

        // Assert
        reports.Count.ShouldBe(ReportCount);
        Share(reports, report => report.EventType == BehaviourEventType.GoodDeedReported).ShouldBe(0.7, Tolerance);
    }

    [TestMethod]
    public void Generate_WhenEveryChildHasSiblings_MatchesReporterTypeShares()
    {
        // Arrange
        var subject = CreateSubject();
        var pool = new ChildPool(ChildPools.CreateChildren(householdCount: 500, childrenPerHousehold: 2));

        // Act
        var reports = subject.Generate(pool, ReportCount, goodDeedShare: 0.7, invalidSiblingShare: 0.1);

        // Assert
        foreach (var (type, share) in BackgroundReportGenerator.ReporterTypeShares)
        {
            Share(reports, report => report.Reporter.Type == type).ShouldBe(share, Tolerance, type.ToString());
        }
    }

    [TestMethod]
    public void Generate_WhenEveryChildIsAnOnlyChild_SendsNoSiblingReports()
    {
        // Arrange
        var subject = CreateSubject();
        var pool = new ChildPool(ChildPools.CreateChildren(householdCount: 1_000, childrenPerHousehold: 1));

        // Act
        var reports = subject.Generate(pool, 10_000, goodDeedShare: 0.7, invalidSiblingShare: 0.1);

        // Assert
        reports.ShouldNotContain(report => report.Reporter.Type == ReporterType.Sibling);
    }

    [TestMethod]
    public void Generate_ForSiblingReports_SendsInvalidSiblingShareFromAnotherHousehold()
    {
        // Arrange
        var subject = CreateSubject();
        var children = ChildPools.CreateChildren(householdCount: 500, childrenPerHousehold: 2);
        var householdByChild = children.ToDictionary(child => child.Id, child => child.HouseholdId);
        var pool = new ChildPool(children);

        // Act
        var siblingReports = subject
            .Generate(pool, ReportCount, goodDeedShare: 0.7, invalidSiblingShare: 0.1)
            .Where(report => report.Reporter.Type == ReporterType.Sibling)
            .ToArray();

        // Assert
        Share(siblingReports, report => householdByChild[report.Reporter.ChildId!.Value] != householdByChild[report.Child.Id])
            .ShouldBe(0.1, Tolerance);
    }

    [TestMethod]
    public void Generate_WhenPoolIsEmpty_ReturnsNoReports()
    {
        // Arrange
        var subject = CreateSubject();

        // Act
        var reports = subject.Generate(ChildPool.Empty, 15, goodDeedShare: 0.7, invalidSiblingShare: 0.1);

        // Assert
        reports.ShouldBeEmpty();
    }

    private static BackgroundReportGenerator CreateSubject() =>
        new(
            new BehaviourReportFactory(new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero)), "AU"),
            new Random(20261224)
        );

    private static double Share(IReadOnlyCollection<BehaviourReport> reports, Func<BehaviourReport, bool> predicate) =>
        (double)reports.Count(predicate) / reports.Count;
}
