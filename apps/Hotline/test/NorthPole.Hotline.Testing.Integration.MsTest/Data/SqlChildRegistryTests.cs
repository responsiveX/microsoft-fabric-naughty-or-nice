using Microsoft.Extensions.Logging.Abstractions;
using NorthPole.Hotline.Children;
using NorthPole.Hotline.Data.Sql;
using Shouldly;

namespace NorthPole.Hotline.Testing.Integration.MsTest.Data;

[TestClass]
public class SqlChildRegistryTests(TestContext testContext)
{
    private CancellationToken CancellationToken => testContext.CancellationToken;

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public async Task SampleHouseholds_ForAustralia_ReturnsEveryChildOfUpToRequestedHouseholds()
    {
        // Arrange
        var subject = CreateSubject();

        // Act
        var children = await subject.SampleHouseholds("AU", 50, CancellationToken);

        // Assert
        children.ShouldNotBeEmpty();
        children.Select(child => child.HouseholdId).Distinct().Count().ShouldBeLessThanOrEqualTo(50);
        children.ShouldAllBe(child => child.Id != Guid.Empty && child.CityId != Guid.Empty);
    }

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public async Task GetChild_ForLittleTimmy_ReturnsHisFeaturedHousehold()
    {
        // Arrange
        var subject = CreateSubject();

        // Act
        var child = await subject.GetChild(FeaturedChildren.LittleTimmyId, CancellationToken);

        // Assert
        child.ShouldNotBeNull();
        child.HouseholdId.ShouldBe(FeaturedChildren.LittleTimmyHouseholdId);
    }

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    public async Task GetChild_ForUnknownChild_ReturnsNull()
    {
        // Arrange
        var subject = CreateSubject();

        // Act
        var child = await subject.GetChild(Guid.NewGuid(), CancellationToken);

        // Assert
        child.ShouldBeNull();
    }

    private static SqlChildRegistry CreateSubject() =>
        new(DevEnvironment.GetRequired("ConnectionStrings:Registry"), NullLogger<SqlChildRegistry>.Instance);
}
